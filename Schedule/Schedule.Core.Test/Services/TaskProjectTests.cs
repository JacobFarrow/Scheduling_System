using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Projects on the Tasks board: related cards that fold into one stack in each column.</summary>
    public class TaskProjectTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.FromHours(-7));

        // The test database marks everything as made by "unit-test-user"
        private static readonly TaskActor Maker = new("unit-test-user", "Alex", IsSupervisor: false, Now);
        private static readonly TaskActor SomeoneElse = new("other-user", "Sam", IsSupervisor: false, Now);
        private static readonly TaskActor Supervisor = new("boss-user", "Windy", IsSupervisor: true, Now);

        private readonly TestDatabase _test = new();
        private readonly TaskService _tasks;

        public TaskProjectTests()
        {
            _tasks = new TaskService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private static TaskInput Card(string title, int? project) =>
            new(title, StoryStyle.FreeText, "A story", null, null, null, null, null, [], null, project);

        private async Task<int> ProjectAsync(string name = "MudBlazor docs", string color = "#0d9488")
        {
            var (result, id) = await _tasks.CreateProjectAsync(_test.Group.Id, name, color);
            Assert.True(result.Success, result.Error);
            return id;
        }

        [Fact]
        public async Task Cards_can_go_in_a_project_and_the_project_counts_its_completed_cards()
        {
            int project = await ProjectAsync();
            var (_, a) = await _tasks.CreateAsync(_test.Group.Id, Card("Install guide", project));
            var (_, b) = await _tasks.CreateAsync(_test.Group.Id, Card("Dialogs guide", project));
            await _tasks.CreateAsync(_test.Group.Id, Card("Not in it", null));

            await _tasks.ApproveStoryAsync(_test.Group.Id, a, Supervisor);
            await _tasks.MoveAsync(_test.Group.Id, a, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(a);
            await _tasks.ApproveWorkAsync(_test.Group.Id, a, Supervisor);

            ProjectSummary summary = Assert.Single(await _tasks.GetProjectsAsync(_test.Group.Id));
            Assert.Equal("MudBlazor docs", summary.Project.Name);
            Assert.Equal("#0d9488", summary.Project.Color);
            Assert.Equal(2, summary.Cards);
            Assert.Equal(1, summary.Done);
            Assert.Equal("MudBlazor docs", (await _tasks.GetAsync(_test.Group.Id, b)).Project.Name);
        }

        [Fact]
        public async Task Moving_a_card_out_of_a_project_shows_in_its_history()
        {
            int project = await ProjectAsync();
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id, Card("Install guide", project));

            await _tasks.UpdateAsync(_test.Group.Id, id, Card("Install guide", null));

            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);
            Assert.Null(card.ProjectId);
            Assert.Contains(card.History, e => e.Text.Contains("the project"));
        }

        [Fact]
        public async Task Projects_need_a_unique_name_and_get_a_colour()
        {
            await ProjectAsync("Docs");
            Assert.False((await _tasks.CreateProjectAsync(_test.Group.Id, "Docs", null)).Result.Success);
            Assert.False((await _tasks.CreateProjectAsync(_test.Group.Id, "  ", null)).Result.Success);

            int other = await ProjectAsync("Other", "not a colour");
            Assert.Equal(TaskService.ProjectColors[0],
                (await _tasks.GetProjectsAsync(_test.Group.Id)).Single(p => p.Project.Id == other).Project.Color);
        }

        [Fact]
        public async Task Only_the_maker_or_a_supervisor_can_change_or_delete_a_project_and_its_cards_stay()
        {
            int project = await ProjectAsync();
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id, Card("Install guide", project));

            Assert.False((await _tasks.UpdateProjectAsync(_test.Group.Id, project, "Renamed", "#dc2626", SomeoneElse)).Success);
            Assert.True((await _tasks.UpdateProjectAsync(_test.Group.Id, project, "Renamed", "#dc2626", Maker)).Success);
            Assert.False((await _tasks.DeleteProjectAsync(_test.Group.Id, project, SomeoneElse)).Success);
            Assert.True((await _tasks.DeleteProjectAsync(_test.Group.Id, project, Supervisor)).Success);

            Assert.Empty(await _tasks.GetProjectsAsync(_test.Group.Id));
            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);
            Assert.NotNull(card);
            Assert.Null(card.ProjectId);
        }

        [Fact]
        public async Task Deleting_a_project_can_delete_its_cards_too_completed_ones_included()
        {
            int project = await ProjectAsync();
            var (_, a) = await _tasks.CreateAsync(_test.Group.Id, Card("Install guide", project));
            var (_, b) = await _tasks.CreateAsync(_test.Group.Id, Card("Dialogs guide", project));
            var (_, keep) = await _tasks.CreateAsync(_test.Group.Id, Card("Not in it", null));
            await _tasks.AddCommentAsync(_test.Group.Id, a, "A comment");
            await _tasks.ApproveStoryAsync(_test.Group.Id, b, Supervisor);
            await _tasks.MoveAsync(_test.Group.Id, b, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(b);
            await _tasks.ApproveWorkAsync(_test.Group.Id, b, Supervisor);

            Assert.True((await _tasks.DeleteProjectAsync(_test.Group.Id, project, Maker, deleteCards: true)).Success);

            Assert.Null(await _tasks.GetAsync(_test.Group.Id, a));
            Assert.Null(await _tasks.GetAsync(_test.Group.Id, b));
            Assert.NotNull(await _tasks.GetAsync(_test.Group.Id, keep));
            Assert.Empty(await _tasks.GetProjectsAsync(_test.Group.Id));
        }

        [Fact]
        public async Task Only_a_supervisor_can_delete_a_projects_cards_that_other_people_wrote()
        {
            // Made by "unit-test-user" (Maker), but one card is written by someone else
            int project = await ProjectAsync();
            var (_, mine) = await _tasks.CreateAsync(_test.Group.Id, Card("Mine", project));
            var (_, theirs) = await _tasks.CreateAsync(_test.Group.Id, Card("Theirs", project));
            TaskCard written = await _tasks.GetAsync(_test.Group.Id, theirs);
            var stored = _test.Db.TaskCards.Single(c => c.Id == theirs);
            stored.CreatedById = "other-user";
            _test.Db.TaskCards.Update(stored);
            await _test.Db.SaveChangesAsync();

            Assert.False((await _tasks.DeleteProjectAsync(_test.Group.Id, project, Maker, deleteCards: true)).Success);
            Assert.NotNull(await _tasks.GetAsync(_test.Group.Id, mine));
            Assert.True((await _tasks.DeleteProjectAsync(_test.Group.Id, project, Supervisor, deleteCards: true)).Success);
            Assert.Null(await _tasks.GetAsync(_test.Group.Id, theirs));
        }

        [Fact]
        public async Task A_project_from_another_group_cant_be_used()
        {
            Group other = await _test.AddGroupAsync("Other team");
            var (_, theirs) = await _tasks.CreateProjectAsync(other.Id, "Theirs", null);

            var (_, id) = await _tasks.CreateAsync(_test.Group.Id, Card("Mine", theirs));

            Assert.Null((await _tasks.GetAsync(_test.Group.Id, id)).ProjectId);
        }
    }
}
