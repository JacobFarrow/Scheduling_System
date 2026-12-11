using System;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>A card's effort (1 to 5) and the pictures and links added to it.</summary>
    public class TaskAttachmentTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(-7));

        // The test database marks everything as added by "unit-test-user"
        private static readonly TaskActor Supervisor = new("boss-user", "Windy", IsSupervisor: true, Now);
        private static readonly TaskActor Adder = new("unit-test-user", "Alex", IsSupervisor: false, Now);
        private static readonly TaskActor SomeoneElse = new("other-user", "Sam", IsSupervisor: false, Now);

        private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

        private readonly TestDatabase _test = new();
        private readonly TaskService _tasks;

        public TaskAttachmentTests()
        {
            _tasks = new TaskService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private static TaskInput Input(int? weight) =>
            new("Stock room", StoryStyle.FreeText, "Tidy the stock room", null, null, null, null, null, [], weight);

        private async Task<int> AddCardAsync()
        {
            var (result, id) = await _tasks.CreateAsync(_test.Group.Id, Input(null));
            Assert.True(result.Success, result.Error);
            return id;
        }

        // ---------- effort ----------

        [Fact]
        public async Task Weight_is_saved_and_shows_in_the_history_when_changed()
        {
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id, Input(3));
            Assert.Equal(3, (await _tasks.GetAsync(_test.Group.Id, id)).Weight);

            await _tasks.UpdateAsync(_test.Group.Id, id, Input(5));

            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);
            Assert.Equal(5, card.Weight);
            Assert.Contains(card.History, e => e.Text.Contains("weight"));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(6)]
        public async Task Weight_must_be_from_1_to_5(int weight)
        {
            var (result, _) = await _tasks.CreateAsync(_test.Group.Id, Input(weight));
            Assert.False(result.Success);
        }

        // ---------- links ----------

        [Fact]
        public async Task Links_get_https_added_and_a_name_from_the_address()
        {
            int id = await AddCardAsync();

            Result result = await _tasks.AddLinkAsync(_test.Group.Id, id, "github.com/team/app/issues/4", null);

            Assert.True(result.Success, result.Error);
            TaskAttachment link = Assert.Single((await _tasks.GetAsync(_test.Group.Id, id)).Attachments);
            Assert.Equal("https://github.com/team/app/issues/4", link.Url);
            Assert.Equal("github.com/team/app/issues/4", link.Name);
            Assert.False(link.IsImage);
        }

        [Theory]
        [InlineData("")]
        [InlineData("javascript:alert(1)")]
        [InlineData("ftp://files.example.com/a")]
        public async Task Only_web_links_are_allowed(string url)
        {
            int id = await AddCardAsync();
            Assert.False((await _tasks.AddLinkAsync(_test.Group.Id, id, url, "x")).Success);
        }

        // ---------- pictures ----------

        [Fact]
        public async Task Pictures_are_saved_and_only_people_in_the_group_can_see_them()
        {
            int id = await AddCardAsync();
            Assert.True((await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("screenshot.png", Png))).Success);

            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);
            TaskAttachment picture = Assert.Single(card.Attachments);
            Assert.True(picture.IsImage);
            Assert.Null(picture.Data); // the card doesn't carry the picture itself
            Assert.Contains(card.History, e => e.Text == "Added “screenshot.png”");

            var image = await _tasks.GetFileAsync(picture.Id, [_test.Group.Id]);
            Assert.NotNull(image);
            Assert.Equal(Png, image.Value.Data);
            Assert.Equal("image/png", image.Value.ContentType);

            Group other = await _test.AddGroupAsync("Other team");
            Assert.Null(await _tasks.GetFileAsync(picture.Id, [other.Id]));
        }

        [Fact]
        public async Task A_card_can_have_up_to_40_files()
        {
            Assert.Equal(40, TaskService.MaxFilesPerCard);
            int id = await AddCardAsync();
            for (int i = 1; i <= 40; i++)
            {
                Assert.True((await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile($"shot-{i}.png", Png))).Success);
            }

            Result oneMore = await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("shot-41.png", Png));
            Assert.False(oneMore.Success);
            Assert.Contains("up to 40", oneMore.Error);
        }

        [Fact]
        public async Task Pictures_and_common_files_can_be_added_but_not_programs_or_huge_files()
        {
            int id = await AddCardAsync();
            Assert.True((await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("notes.pdf", Png))).Success);
            Assert.True((await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("plan.docx", Png))).Success);
            Assert.False((await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("setup.exe", Png))).Success);
            Assert.False((await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("a.svg", Png))).Success);
            Assert.False((await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("big.pdf", new byte[TaskService.MaxFileBytes + 1]))).Success);

            TaskAttachment pdf = (await _tasks.GetAsync(_test.Group.Id, id)).Attachments[0];
            Assert.Equal("application/pdf", pdf.ContentType);
            Assert.False(pdf.IsImage);
            Assert.False(pdf.IsLink);
        }

        [Fact]
        public async Task Html_documents_can_be_added_and_are_marked_as_documents_to_view()
        {
            int id = await AddCardAsync();
            byte[] page = System.Text.Encoding.UTF8.GetBytes("<!doctype html><style>h1{color:red}</style><h1>Guide</h1><script>1</script>");

            Assert.True((await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("MudBlazor guide.html", page))).Success);

            TaskAttachment doc = Assert.Single((await _tasks.GetAsync(_test.Group.Id, id)).Attachments);
            Assert.Equal("text/html", doc.ContentType);
            Assert.True(doc.IsDocument);
            Assert.False(doc.IsImage);
            Assert.Equal("text/html", TaskService.FileType("notes.HTM"));
        }

        [Fact]
        public async Task A_documents_pictures_are_found_on_its_card_by_file_name_and_missing_ones_are_listed()
        {
            int id = await AddCardAsync();
            int other = await AddCardAsync();
            byte[] page = System.Text.Encoding.UTF8.GetBytes(
                "<img src=\"documentation-assets/open-terminal.png\"><img src='documentation-assets/step%202.png'>" +
                "<img src=\"https://example.com/logo.png\"><img src=\"data:image/png;base64,AA\"><a href=\"#top\">top</a>");
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("guide.html", page));
            await _tasks.AddFileAsync(_test.Group.Id, other, new NewFile("step 2.png", Png)); // on a different card
            int doc = (await _tasks.GetAsync(_test.Group.Id, id)).Attachments.Single().Id;

            Assert.Equal(new[] { "open-terminal.png", "step 2.png" }, await _tasks.GetMissingDocumentFilesAsync(_test.Group.Id, doc));
            Assert.Null(await _tasks.GetDocumentFileAsync(doc, "documentation-assets/step%202.png"));

            // A big screenshot saved as .jpg still counts as the .png the page asks for
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("open-terminal.jpg", Png));
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("step 2.png", Png));

            Assert.Empty(await _tasks.GetMissingDocumentFilesAsync(_test.Group.Id, doc));
            var found = await _tasks.GetDocumentFileAsync(doc, "documentation-assets/open-terminal.png");
            Assert.Equal("image/jpeg", found?.ContentType);
            Assert.NotNull(await _tasks.GetDocumentFileAsync(doc, "documentation-assets/step%202.png"));
            Assert.Null(await _tasks.GetDocumentFileAsync(doc, "guide.html")); // never hands out documents this way
            Assert.Equal("guide.html", (await _tasks.GetDocumentAsync(doc))?.Name);
        }

        [Fact]
        public async Task The_viewer_gets_the_document_with_its_pictures_put_into_the_page()
        {
            int id = await AddCardAsync();
            byte[] page = System.Text.Encoding.UTF8.GetBytes(
                "<h1>Café</h1><img src=\"documentation-assets/step-1.png\" alt=x><img src='missing.png'><img src=\"https://example.com/a.png\">");
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("guide.html", page));
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("step-1.png", Png));
            int doc = (await _tasks.GetAsync(_test.Group.Id, id)).Attachments.First(a => a.IsDocument).Id;

            string html = System.Text.Encoding.UTF8.GetString((await _tasks.GetDocumentWithPicturesAsync(doc))!.Value.Data);

            Assert.Contains("<h1>Café</h1>", html);
            Assert.Contains("src=\"data:image/png;base64," + Convert.ToBase64String(Png) + "\" alt=x>", html);
            Assert.Contains("src='missing.png'", html);                  // not on the card: left alone
            Assert.Contains("src=\"https://example.com/a.png\"", html);      // web addresses: left alone
        }

        // ---------- files on comments ----------

        [Fact]
        public async Task Comments_can_have_pictures_and_files_or_just_files()
        {
            int id = await AddCardAsync();
            Assert.True((await _tasks.AddCommentAsync(_test.Group.Id, id, "Here's the error",
                [new NewFile("error.png", Png), new NewFile("log.txt", Png)])).Success);
            Assert.True((await _tasks.AddCommentAsync(_test.Group.Id, id, "", [new NewFile("only.pdf", Png)])).Success);
            Assert.False((await _tasks.AddCommentAsync(_test.Group.Id, id, "", [])).Success);
            Assert.False((await _tasks.AddCommentAsync(_test.Group.Id, id, "x", [new NewFile("bad.exe", Png)])).Success);

            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);
            Assert.Equal(2, card.Comments.Count);
            Assert.Equal(new[] { "error.png", "log.txt" }, card.Comments[0].Attachments.Select(a => a.Name));
            Assert.True(card.Comments[0].Attachments[0].IsImage);
            Assert.Single(card.Comments[1].Attachments);
        }

        [Fact]
        public async Task Deleting_a_comment_or_its_card_removes_the_files_on_it()
        {
            int id = await AddCardAsync();
            await _tasks.AddCommentAsync(_test.Group.Id, id, "One", [new NewFile("a.png", Png)]);
            await _tasks.AddCommentAsync(_test.Group.Id, id, "Two", [new NewFile("b.png", Png)]);
            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);

            Assert.True((await _tasks.DeleteCommentAsync(_test.Group.Id, card.Comments[0].Id, Adder)).Success);
            Assert.Equal("b.png", Assert.Single(_test.Db.TaskAttachments).Name);

            Assert.True((await _tasks.DeleteAsync(_test.Group.Id, id, Adder)).Success);
            Assert.Empty(_test.Db.TaskAttachments);
        }

        [Fact]
        public async Task The_board_knows_how_many_pictures_and_links_each_card_has()
        {
            int id = await AddCardAsync();
            await _tasks.AddLinkAsync(_test.Group.Id, id, "https://example.com", "Example");
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("shot.jpg", Png));

            TaskCard onBoard = (await _tasks.GetBoardAsync(_test.Group.Id)).Single(c => c.Id == id);
            Assert.Equal(2, onBoard.Attachments.Count);
        }

        // ---------- removing ----------

        [Fact]
        public async Task People_on_the_card_can_remove_its_files_but_others_cant()
        {
            int id = await AddCardAsync();
            await _tasks.AddLinkAsync(_test.Group.Id, id, "https://example.com/a", "A");
            int link = (await _tasks.GetAsync(_test.Group.Id, id)).Attachments.Single().Id;
            Employee onCard = await _test.AddEmployeeAsync("Priya Patel");
            Employee notOnCard = await _test.AddEmployeeAsync("Sam Rivera");
            await _tasks.PickUpAsync(_test.Group.Id, id, onCard.Id);

            Assert.False((await _tasks.DeleteAttachmentAsync(_test.Group.Id, link, new TaskActor(notOnCard.UserId, "Sam", false, Now))).Success);
            Assert.True((await _tasks.DeleteAttachmentAsync(_test.Group.Id, link, new TaskActor(onCard.UserId, "Priya", false, Now))).Success);
            Assert.Empty((await _tasks.GetAsync(_test.Group.Id, id)).Attachments);
        }

        // ---------- supervisor comments ----------

        [Fact]
        public async Task Supervisor_comments_are_kept_apart_and_only_supervisors_can_write_them()
        {
            int id = await AddCardAsync();

            Assert.False((await _tasks.AddCommentAsync(_test.Group.Id, id, "Not yet", supervisorNote: true, bySupervisor: false)).Success);
            Assert.True((await _tasks.AddCommentAsync(_test.Group.Id, id, "Add who it's for", supervisorNote: true, bySupervisor: true)).Success);
            Assert.True((await _tasks.AddCommentAsync(_test.Group.Id, id, "On it")).Success);

            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);
            TaskComment note = card.Comments.Single(c => c.Text == "Add who it's for");
            Assert.True(note.IsSupervisorNote);
            Assert.True(note.IsFromSupervisor);
            Assert.False(card.Comments.Single(c => c.Text == "On it").IsFromSupervisor);
        }


        [Fact]
        public async Task Deleting_a_card_removes_its_pictures_and_links()
        {
            int id = await AddCardAsync();
            await _tasks.AddLinkAsync(_test.Group.Id, id, "https://example.com", "Example");
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("shot.jpg", Png));

            Assert.True((await _tasks.DeleteAsync(_test.Group.Id, id, Adder)).Success);

            Assert.Null(await _tasks.GetAsync(_test.Group.Id, id));
            Assert.Empty(_test.Db.TaskAttachments);
        }

        [Fact]
        public async Task You_can_remove_what_you_added_and_supervisors_can_remove_anything()
        {
            int id = await AddCardAsync();
            await _tasks.AddLinkAsync(_test.Group.Id, id, "https://example.com/a", "A");
            await _tasks.AddLinkAsync(_test.Group.Id, id, "https://example.com/b", "B");
            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);

            Assert.False((await _tasks.DeleteAttachmentAsync(_test.Group.Id, card.Attachments[0].Id, SomeoneElse)).Success);
            Assert.True((await _tasks.DeleteAttachmentAsync(_test.Group.Id, card.Attachments[0].Id, Adder)).Success);
            Assert.True((await _tasks.DeleteAttachmentAsync(_test.Group.Id, card.Attachments[1].Id, Supervisor)).Success);

            card = await _tasks.GetAsync(_test.Group.Id, id);
            Assert.Empty(card.Attachments);
            Assert.Contains(card.History, e => e.Text == "Removed the link “A”");
        }

        [Fact]
        public async Task Several_files_and_links_can_be_removed_at_once_by_whoever_could_remove_each()
        {
            int id = await AddCardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("a.png", Png));
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("b.pdf", Png));
            await _tasks.AddLinkAsync(_test.Group.Id, id, "https://example.com/a", "A");
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("keep.png", Png));
            int[] ids = [.. (await _tasks.GetAsync(_test.Group.Id, id)).Attachments.Where(a => a.Name != "keep.png").Select(a => a.Id)];

            var (refused, _, left) = await _tasks.DeleteAttachmentsAsync(_test.Group.Id, id, ids, SomeoneElse);
            Assert.False(refused.Success);
            Assert.Equal(3, left);

            var (result, removed, _) = await _tasks.DeleteAttachmentsAsync(_test.Group.Id, id, ids, Adder);
            Assert.True(result.Success, result.Error);
            Assert.Equal(3, removed);
            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);
            Assert.Equal("keep.png", Assert.Single(card.Attachments).Name);
            Assert.Contains(card.History, e => e.Text.StartsWith("Removed 3 pictures, files and links"));
        }

        [Fact]
        public async Task A_file_named_like_one_already_on_the_card_gets_a_free_name()
        {
            int id = await AddCardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("Screenshot.png", Png));
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("Screenshot.png", Png));
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("screenshot.png", Png));

            Assert.Equal(["Screenshot.png", "Screenshot (2).png", "screenshot (3).png"],
                (await _tasks.GetAsync(_test.Group.Id, id)).Attachments.Select(a => a.Name));
        }
    }
}
