using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Docs: approved card documents arriving by themselves, documents added straight to Docs, and versions.</summary>
    public class DocTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(-7));
        private static readonly TaskActor Boss = new("boss-user", "Ruben", IsSupervisor: true, Now);
        private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

        private readonly TestDatabase _test = new();
        private readonly TaskService _tasks;
        private readonly DocService _docs;

        public DocTests()
        {
            _tasks = new TaskService(_test.Factory);
            _docs = new DocService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private static byte[] Page(string body) => Encoding.UTF8.GetBytes($"<!doctype html><body>{body}</body>");

        private string PageText(int versionId) => Encoding.UTF8.GetString(_docs.GetVersionPageAsync(versionId).Result!.Value.Data);

        /// <summary>A card with a document (and its picture) in Review, ready to approve.</summary>
        private async Task<int> CardInReviewAsync(int? project = null)
        {
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id,
                new TaskInput("Install guide", StoryStyle.FreeText, "A story", null, null, null, null, null, [], null, project));
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("MudBlazor-Installation.html", Page("<img src=\"documentation-assets/step.png\">")));
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("step.png", Png));
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Boss);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0);
            return id;
        }

        [Fact]
        public async Task Approving_a_card_puts_its_documents_in_Docs_with_their_pictures()
        {
            var (_, project) = await _tasks.CreateProjectAsync(_test.Group.Id, "MudBlazor docs", null);
            int card = await CardInReviewAsync(project);
            Assert.Empty(await _docs.GetAsync(_test.Group.Id)); // not until it's approved

            await _tasks.ApproveWorkAsync(_test.Group.Id, card, Boss);

            DocSummary doc = Assert.Single(await _docs.GetAsync(_test.Group.Id));
            Assert.Equal("MudBlazor Installation", doc.Doc.Title);
            Assert.True(doc.Doc.IsApproved);
            Assert.Equal(project, doc.Doc.ProjectId);
            Assert.Equal(card, doc.Doc.TaskCardId);
            Assert.Contains("data:image/png;base64," + Convert.ToBase64String(Png), PageText(doc.LatestVersionId));
        }

        [Fact]
        public async Task Approving_the_card_again_adds_a_new_version_and_keeps_the_old_one()
        {
            int card = await CardInReviewAsync();
            await _tasks.ApproveWorkAsync(_test.Group.Id, card, Boss);
            await _tasks.RestoreAsync(_test.Group.Id, card, Boss);
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("MudBlazor-Installation.html", Page("Fixed")));
            await _tasks.MoveAsync(_test.Group.Id, card, TaskColumn.Review, 0, Boss);
            await _tasks.ApproveWorkAsync(_test.Group.Id, card, Boss);

            DocSummary doc = Assert.Single(await _docs.GetAsync(_test.Group.Id));
            Assert.Equal(2, doc.Versions);
            Assert.Contains("Fixed", PageText(doc.LatestVersionId));
            var versions = await _docs.GetVersionsAsync(_test.Group.Id, doc.Doc.Id);
            Assert.Equal(new[] { 2, 1 }, versions.Select(v => v.Number));
        }

        [Fact]
        public async Task Anyone_can_add_and_manage_their_documents_but_approved_ones_take_a_supervisor()
        {
            var (added, id) = await _docs.AddAsync(_test.Group.Id, "", null, new NewFile("Team-Setup.html", Page("<img src='a.png'>")), [new NewFile("a.png", Png)]);
            Assert.True(added.Success, added.Error);
            Assert.False((await _docs.AddAsync(_test.Group.Id, "Notes", null, new NewFile("notes.pdf", Png))).Result.Success);

            DocSummary mine = Assert.Single(await _docs.GetAsync(_test.Group.Id));
            Assert.Equal("Team Setup", mine.Doc.Title);
            Assert.False(mine.Doc.IsApproved);
            Assert.Contains("data:image/png", PageText(mine.LatestVersionId));
            Assert.True((await _docs.UpdateAsync(_test.Group.Id, id, "Team setup guide", null, isSupervisor: false)).Success);
            Assert.True((await _docs.AddVersionAsync(_test.Group.Id, id, new NewFile("Team-Setup.html", Page("v2")), null, isSupervisor: false)).Success);

            int card = await CardInReviewAsync();
            await _tasks.ApproveWorkAsync(_test.Group.Id, card, Boss);
            int approved = (await _docs.GetAsync(_test.Group.Id)).Single(d => d.Doc.IsApproved).Doc.Id;
            Assert.False((await _docs.UpdateAsync(_test.Group.Id, approved, "Renamed", null, isSupervisor: false)).Success);
            Assert.False((await _docs.DeleteAsync(_test.Group.Id, approved, isSupervisor: false)).Success);
            Assert.True((await _docs.DeleteAsync(_test.Group.Id, approved, isSupervisor: true)).Success);
            Assert.True((await _docs.DeleteAsync(_test.Group.Id, id, isSupervisor: false)).Success);
            Assert.Empty(await _docs.GetAsync(_test.Group.Id));
        }

        [Fact]
        public async Task Docs_stay_when_their_card_or_project_is_deleted_and_search_finds_them()
        {
            var (_, project) = await _tasks.CreateProjectAsync(_test.Group.Id, "MudBlazor docs", null);
            int card = await CardInReviewAsync(project);
            await _tasks.ApproveWorkAsync(_test.Group.Id, card, Boss);

            Assert.Single(await _docs.GetAsync(_test.Group.Id, "mudblazor"));
            Assert.Empty(await _docs.GetAsync(_test.Group.Id, "payroll"));

            await _tasks.DeleteProjectAsync(_test.Group.Id, project, Boss, deleteCards: true);

            DocSummary doc = Assert.Single(await _docs.GetAsync(_test.Group.Id));
            Assert.Null(doc.Doc.ProjectId);
            Assert.Null(doc.Doc.TaskCardId);
        }
    }
}
