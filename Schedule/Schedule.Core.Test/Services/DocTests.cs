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
    /// <summary>
    /// Docs: card files arriving in folders for their card and project, replacing a file on a card, approving, removing,
    /// and files and folders added straight to Docs.
    /// </summary>
    public class DocTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(-7));
        private static readonly TaskActor Boss = new("boss-user", "Ruben", IsSupervisor: true, Now);
        private static readonly TaskActor Me = new("unit-test-user", "Me", IsSupervisor: false, Now);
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

        private async Task<string> FileTextAsync(int versionId) => Encoding.UTF8.GetString((await _docs.GetVersionFileAsync(versionId))!.Value.Data);

        private Task<DocLibrary> LibraryAsync() => _docs.GetLibraryAsync(_test.Group.Id);

        private async Task<int> CardAsync(int? project = null)
        {
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id,
                new TaskInput("Install guide", StoryStyle.FreeText, "A story", null, null, null, null, null, [], null, project));
            return id;
        }

        private async Task<int> AttachmentIdAsync(int card, string name) =>
            (await _tasks.GetAsync(_test.Group.Id, card)).Attachments.Single(a => a.Name == name).Id;

        [Fact]
        public async Task Card_files_go_into_a_folder_for_the_card_inside_its_project_with_pictures_kept_apart()
        {
            var (_, project) = await _tasks.CreateProjectAsync(_test.Group.Id, "MudBlazor docs", null);
            int card = await CardAsync(project);
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("MudBlazor-Installation.html", Page("<img src=\"documentation-assets/step.png\">")));
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("step.png", Png)); // after the page: still shows in it
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("notes.pdf", Png));

            DocLibrary library = await LibraryAsync();
            DocFolder projectFolder = Assert.Single(library.FoldersIn(null));
            Assert.Equal("MudBlazor docs", DocService.FolderName(projectFolder));
            DocFolder cardFolder = Assert.Single(library.FoldersIn(projectFolder.Id));
            Assert.Equal("Install guide", DocService.FolderName(cardFolder));
            DocFolder pictures = Assert.Single(library.FoldersIn(cardFolder.Id));
            Assert.True(pictures.IsPictures);

            Assert.Equal(new[] { "MudBlazor Installation", "notes" }, library.DocsIn(cardFolder.Id).Select(d => d.Doc.Title));
            Assert.Equal("step", Assert.Single(library.DocsIn(pictures.Id)).Doc.Title);
            Assert.All(library.Docs, d => Assert.False(d.Doc.IsApproved)); // not until the card is approved

            DocSummary page = library.Docs.Single(d => d.IsPage);
            Assert.Contains("data:image/png;base64," + Convert.ToBase64String(Png), await FileTextAsync(page.LatestVersionId));
        }

        [Fact]
        public async Task Replacing_a_file_on_the_card_adds_a_new_version_in_Docs_and_keeps_the_old_one()
        {
            int card = await CardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("guide.html", Page("First")));
            int file = await AttachmentIdAsync(card, "guide.html");

            Assert.True((await _tasks.ReplaceFileAsync(_test.Group.Id, file, new NewFile("guide.html", Page("Fixed")), Me)).Success);

            TaskCard detail = await _tasks.GetAsync(_test.Group.Id, card);
            Assert.Equal(file, Assert.Single(detail.Attachments).Id); // the same file on the card, now newer
            DocSummary doc = Assert.Single((await LibraryAsync()).Docs);
            Assert.Equal(2, doc.Versions);
            Assert.Contains("Fixed", await FileTextAsync(doc.LatestVersionId));
            var versions = await _docs.GetVersionsAsync(_test.Group.Id, doc.Doc.Id);
            Assert.Contains("First", await FileTextAsync(versions[1].Id));

            // Adding a file with the same name without replacing gets a free name, so it's a file of its own
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("guide.html", Page("Third")));
            Assert.Equal(["guide (2).html", "guide.html"], (await LibraryAsync()).Docs.Select(d => d.FileName).Order());
        }

        [Fact]
        public async Task Approving_the_card_approves_its_files_and_removing_a_file_takes_it_out_of_Docs_unless_approved()
        {
            int card = await CardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("keep.html", Page("Keep")));
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("drop.html", Page("Drop")));

            // Removing a file that isn't approved takes it out of Docs too
            await _tasks.DeleteAttachmentAsync(_test.Group.Id, await AttachmentIdAsync(card, "drop.html"), Boss);
            Assert.Equal("keep", Assert.Single((await LibraryAsync()).Docs).Doc.Title);

            await _tasks.ApproveStoryAsync(_test.Group.Id, card, Boss);
            await _tasks.MoveAsync(_test.Group.Id, card, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(card);
            await _tasks.ApproveWorkAsync(_test.Group.Id, card, Boss);
            DocSummary approved = Assert.Single((await LibraryAsync()).Docs);
            Assert.True(approved.Doc.IsApproved);
            Assert.True((await _docs.GetVersionsAsync(_test.Group.Id, approved.Doc.Id))[0].FromApprovedCard);

            // Approved files stay in Docs even once they're off the card
            await _tasks.RestoreAsync(_test.Group.Id, card, Boss);
            await _tasks.DeleteAttachmentAsync(_test.Group.Id, await AttachmentIdAsync(card, "keep.html"), Boss);
            Assert.Single((await LibraryAsync()).Docs);
        }

        [Fact]
        public async Task Deleting_a_card_keeps_approved_files_and_tidies_away_empty_folders()
        {
            int unapproved = await CardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, unapproved, new NewFile("draft.html", Page("Draft")));
            await _tasks.AddFileAsync(_test.Group.Id, unapproved, new NewFile("shot.png", Png));
            await _tasks.DeleteAsync(_test.Group.Id, unapproved, Boss);
            DocLibrary library = await LibraryAsync();
            Assert.Empty(library.Docs);
            Assert.Empty(library.Folders);

            int approved = await CardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, approved, new NewFile("final.html", Page("Final")));
            await _tasks.ApproveStoryAsync(_test.Group.Id, approved, Boss);
            await _tasks.MoveAsync(_test.Group.Id, approved, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(approved);
            await _tasks.ApproveWorkAsync(_test.Group.Id, approved, Boss);
            await _tasks.DeleteAsync(_test.Group.Id, approved, Boss);

            library = await LibraryAsync();
            DocSummary kept = Assert.Single(library.Docs);
            Assert.Null(kept.Doc.TaskCardId);
            DocFolder folder = Assert.Single(library.Folders);
            Assert.Equal("Install guide", DocService.FolderName(folder)); // keeps the card's name
            Assert.Equal(folder.Id, kept.Doc.FolderId);
        }

        [Fact]
        public async Task A_cards_folder_moves_when_the_card_changes_project_and_project_folders_outlive_their_project()
        {
            var (_, first) = await _tasks.CreateProjectAsync(_test.Group.Id, "First", null);
            var (_, second) = await _tasks.CreateProjectAsync(_test.Group.Id, "Second", null);
            int card = await CardAsync(first);
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("guide.html", Page("Guide")));

            await _tasks.UpdateAsync(_test.Group.Id, card,
                new TaskInput("Install guide", StoryStyle.FreeText, "A story", null, null, null, null, null, [], null, second));

            DocLibrary library = await LibraryAsync();
            DocFolder top = Assert.Single(library.FoldersIn(null)); // the first project's empty folder went
            Assert.Equal(second, top.ProjectId);
            Assert.Single(library.FoldersIn(top.Id));

            await _tasks.DeleteProjectAsync(_test.Group.Id, second, Boss);
            top = Assert.Single((await LibraryAsync()).FoldersIn(null));
            Assert.Null(top.ProjectId);
            Assert.Equal("Second", DocService.FolderName(top));
        }

        [Fact]
        public async Task Files_already_on_cards_are_copied_in_once_and_older_copies_are_matched_up_and_filed()
        {
            var (_, project) = await _tasks.CreateProjectAsync(_test.Group.Id, "MudBlazor docs", null);
            int open = await CardAsync(project);
            int finished = await CardAsync();
            await _tasks.ApproveStoryAsync(_test.Group.Id, finished, Boss);
            await _tasks.MoveAsync(_test.Group.Id, finished, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(finished);
            await _tasks.ApproveWorkAsync(_test.Group.Id, finished, Boss);

            // As things were before card files went to Docs: files on the cards only, and an approved copy of the
            // finished card's page at the top of Docs (made when it was approved), not knowing its card file
            await using (var db = _test.Factory.Create())
            {
                db.TaskAttachments.AddRange(
                    new TaskAttachment { TaskCardId = open, Name = "guide.html", ContentType = "text/html", Data = Page("Guide") },
                    new TaskAttachment { TaskCardId = open, Name = "shot.png", ContentType = "image/png", Data = Png },
                    new TaskAttachment { TaskCardId = open, Name = "a link", Url = "https://example.com" },
                    new TaskAttachment { TaskCardId = finished, Name = "final.html", ContentType = "text/html", Data = Page("Final") });
                db.Docs.Add(new Doc
                {
                    GroupId = _test.Group.Id, Title = "final", TaskCardId = finished, SourceFileName = "final.html", IsApproved = true,
                    Versions = [new DocVersion { Number = 1, FileName = "final.html", Data = Page("Final"), FromApprovedCard = true }]
                });
                await db.SaveChangesAsync();
            }

            Assert.Equal(2, await _docs.CopyExistingCardFilesAsync());

            DocLibrary library = await LibraryAsync();
            Assert.Equal(3, library.Docs.Count); // the link isn't a file, and the approved page wasn't copied twice
            DocSummary final = library.Docs.Single(d => d.Doc.TaskCardId == finished);
            Assert.Equal(1, final.Versions);
            Assert.True(final.Doc.IsApproved);
            Assert.Equal("Install guide", DocService.FolderName(library.Find(final.Doc.FolderId)!)); // filed in its card's folder

            DocSummary guide = library.Docs.Single(d => d.Doc.Title == "guide");
            Assert.False(guide.Doc.IsApproved);
            TaskAttachment onCard = (await _tasks.GetAsync(_test.Group.Id, open)).Attachments.Single(a => a.Name == "guide.html");
            Assert.Equal(onCard.CreatedOn, guide.UpdatedOn); // shows when it was added to the card, not when it was copied
            Assert.Equal(onCard.CreatedByName, guide.UpdatedBy);
            Assert.Equal("MudBlazor docs › Install guide", library.PathText(guide.Doc.FolderId));
            Assert.True(library.Find(library.Docs.Single(d => d.IsPicture).Doc.FolderId)!.IsPictures);

            // Running it again copies nothing more
            Assert.Equal(0, await _docs.CopyExistingCardFilesAsync());
            Assert.Equal(3, (await LibraryAsync()).Docs.Count);
        }

        [Fact]
        public async Task Anyone_can_make_folders_and_add_files_but_approved_files_take_a_supervisor()
        {
            var (made, folder) = await _docs.CreateFolderAsync(_test.Group.Id, "Guides", null);
            Assert.True(made.Success, made.Error);
            var (_, inner) = await _docs.CreateFolderAsync(_test.Group.Id, "Setup", folder);
            Assert.False((await _docs.CreateFolderAsync(_test.Group.Id, "guides", null)).Result.Success); // same name, same place

            // A page with the picture it uses goes in as one file; the spreadsheet on its own
            var (added, count, _) = await _docs.AddFilesAsync(_test.Group.Id, inner,
                [new NewFile("Team-Setup.html", Page("<img src='a.png'>")), new NewFile("a.png", Png), new NewFile("hours.xlsx", Png)]);
            Assert.True(added.Success, added.Error);
            Assert.Equal(2, count);
            DocLibrary library = await LibraryAsync();
            DocSummary page = library.DocsIn(inner).Single(d => d.IsPage);
            Assert.Contains("data:image/png", await FileTextAsync(page.LatestVersionId));
            Assert.Equal("Guides › Setup", library.PathText(inner));
            Assert.Equal(2, library.Search("setup").Docs.Count); // found by the folder they're in

            // Folders can move, but not into themselves, and only empty ones can be deleted
            Assert.False((await _docs.MoveFolderAsync(_test.Group.Id, folder, inner)).Success);
            Assert.True((await _docs.MoveFolderAsync(_test.Group.Id, inner, null)).Success);
            Assert.False((await _docs.DeleteFolderAsync(_test.Group.Id, inner)).Success);
            Assert.True((await _docs.DeleteFolderAsync(_test.Group.Id, folder)).Success);

            // Approved files: only supervisors can change or remove them
            int card = await CardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("final.html", Page("Final")));
            await _tasks.ApproveStoryAsync(_test.Group.Id, card, Boss);
            await _tasks.MoveAsync(_test.Group.Id, card, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(card);
            await _tasks.ApproveWorkAsync(_test.Group.Id, card, Boss);
            int approved = (await LibraryAsync()).Docs.Single(d => d.Doc.IsApproved).Doc.Id;
            Assert.False((await _docs.UpdateAsync(_test.Group.Id, approved, "Renamed", null, isSupervisor: false)).Success);
            Assert.False((await _docs.DeleteAsync(_test.Group.Id, approved, isSupervisor: false)).Success);
            Assert.True((await _docs.DeleteAsync(_test.Group.Id, approved, isSupervisor: true)).Success);
            Assert.True((await _docs.UpdateAsync(_test.Group.Id, page.Doc.Id, "Team setup guide", null, isSupervisor: false)).Success);
        }

        [Fact]
        public async Task A_file_with_a_name_already_in_the_folder_replaces_it_or_gets_a_free_name()
        {
            var (_, folder) = await _docs.CreateFolderAsync(_test.Group.Id, "Guides", null);
            await _docs.AddFilesAsync(_test.Group.Id, folder, [new NewFile("plan.pdf", Png), new NewFile("Guide.html", Page("<img src='a.png'>"))]);

            // Only the plan clashes: a picture going inside a page doesn't count, and names match whatever the letters' size
            var (clashes, taken) = await _docs.FindClashesAsync(_test.Group.Id, folder,
                [new NewFile("PLAN.pdf", Png), new NewFile("new.html", Page("<img src='a.png'>")), new NewFile("a.png", Png)], isSupervisor: false);
            Assert.Equal("PLAN.pdf", Assert.Single(clashes).FileName);
            Assert.True(clashes[0].CanReplace);
            Assert.Contains("Guide.html", taken);

            // Replace: a newer version of the same file. Not replaced: added as "plan (2).pdf", then "plan (3).pdf"
            var (result, added, replaced) = await _docs.AddFilesAsync(_test.Group.Id, folder, [new NewFile("plan.pdf", Png)], replace: ["plan.pdf"]);
            Assert.True(result.Success, result.Error);
            Assert.Equal((0, 1), (added, replaced));
            await _docs.AddFilesAsync(_test.Group.Id, folder, [new NewFile("plan.pdf", Png)]);
            await _docs.AddFilesAsync(_test.Group.Id, folder, [new NewFile("plan.pdf", Png)]);
            DocLibrary library = await LibraryAsync();
            Assert.Equal(["Guide.html", "plan (2).pdf", "plan (3).pdf", "plan.pdf"], library.DocsIn(folder).Select(d => d.FileName).Order());
            Assert.Equal(2, library.DocsIn(folder).Single(d => d.FileName == "plan.pdf").Versions);

            Assert.Equal("a (2).png", TaskService.FreeName("a.png", ["A.PNG"]));
            Assert.Equal("a (3).png", TaskService.FreeName("a (2).png", ["a.png", "a (2).png"]));
            Assert.Equal("new.png", TaskService.FreeName("new.png", ["a.png"]));
        }

        [Fact]
        public async Task Several_files_and_folders_can_be_deleted_at_once_leaving_full_folders_and_approved_files()
        {
            var (_, outer) = await _docs.CreateFolderAsync(_test.Group.Id, "Old", null);
            var (_, inner) = await _docs.CreateFolderAsync(_test.Group.Id, "Older", outer);
            var (_, full) = await _docs.CreateFolderAsync(_test.Group.Id, "Keep", null);
            await _docs.AddFilesAsync(_test.Group.Id, null, [new NewFile("a.pdf", Png), new NewFile("b.pdf", Png)]);
            await _docs.AddFilesAsync(_test.Group.Id, full, [new NewFile("c.pdf", Png)]);

            int card = await CardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("final.html", Page("Final")));
            await _tasks.ApproveStoryAsync(_test.Group.Id, card, Boss);
            await _tasks.MoveAsync(_test.Group.Id, card, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(card);
            await _tasks.ApproveWorkAsync(_test.Group.Id, card, Boss);

            DocLibrary library = await LibraryAsync();
            int[] files = [.. library.Docs.Where(d => d.Doc.FolderId == null || d.Doc.IsApproved).Select(d => d.Doc.Id)];
            DocService.DeleteManyOutcome done = await _docs.DeleteManyAsync(_test.Group.Id, files, [outer, inner, full], isSupervisor: false);

            // Both plain files, and the folder with only a chosen folder in it; the approved file and the full folder stay
            Assert.Equal(new DocService.DeleteManyOutcome(Files: 2, Folders: 2, ApprovedLeft: 1, FullFoldersLeft: 1), done);
            library = await LibraryAsync();
            Assert.Equal(["c.pdf", "final.html"], library.Docs.Select(d => d.FileName).Order());
            Assert.NotNull(library.Find(full));
            Assert.Null(library.Find(outer));
        }

        [Fact]
        public async Task Feedback_keeps_its_colour_and_drawing()
        {
            int card = await CardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("guide.html", Page("Step one. Step two.")));
            var (docId, _) = (await _docs.FindForCardFileAsync(_test.Group.Id, await AttachmentIdAsync(card, "guide.html")))!.Value;
            const string drawing = "{\"w\":800,\"strokes\":[{\"c\":\"#ef4444\",\"s\":3,\"h\":false,\"p\":[10,10,40,60]}]}";

            var (drawn, drawnId) = await _docs.AddFeedbackAsync(_test.Group.Id, docId, 1, "Circle this", color: "#ef4444", drawing: drawing);
            Assert.True(drawn.Success, drawn.Error);
            var (green, greenId) = await _docs.AddFeedbackAsync(_test.Group.Id, docId, 1, "Good", "Step one", "", ". ", color: "#4ade80");
            Assert.True(green.Success, green.Error);

            var feedback = await _docs.GetFeedbackAsync(_test.Group.Id, docId);
            Assert.Equal(("#ef4444", drawing), (feedback.Single(f => f.Id == drawnId).Color, feedback.Single(f => f.Id == drawnId).Drawing));
            Assert.Equal("#4ade80", feedback.Single(f => f.Id == greenId).Color);

            // Only the colours on offer, and only real drawings
            Assert.False((await _docs.AddFeedbackAsync(_test.Group.Id, docId, 1, "x", color: "#123456")).Result.Success);
            Assert.False((await _docs.AddFeedbackAsync(_test.Group.Id, docId, 1, "x", drawing: "not a drawing")).Result.Success);
            Assert.False((await _docs.AddFeedbackAsync(_test.Group.Id, docId, 1, "x", drawing: "{\"w\":800,\"strokes\":[]}")).Result.Success);
            Assert.False((await _docs.AddFeedbackAsync(_test.Group.Id, docId, 1, "x", drawing: new string(' ', 10) + "{\"w\":1,\"strokes\":[1]}" + new string(' ', DocService.MaxDrawing))).Result.Success);
        }

        [Fact]
        public async Task Feedback_on_the_whole_file_or_highlighted_words_can_be_ticked_off_and_stays_in_the_history()
        {
            int card = await CardAsync();
            await _tasks.AddFileAsync(_test.Group.Id, card, new NewFile("guide.html", Page("Step one. Step two.")));
            var (docId, version) = (await _docs.FindForCardFileAsync(_test.Group.Id, await AttachmentIdAsync(card, "guide.html")))!.Value;
            Assert.Equal(1, version);

            var (general, _) = await _docs.AddFeedbackAsync(_test.Group.Id, docId, 1, "  Add a title  ");
            Assert.True(general.Success, general.Error);
            var (onWords, wordsId) = await _docs.AddFeedbackAsync(_test.Group.Id, docId, 1, "Say which button", "Step two", "Step one. ", ".");
            Assert.True(onWords.Success, onWords.Error);
            Assert.False((await _docs.AddFeedbackAsync(_test.Group.Id, docId, 1, "   ")).Result.Success);
            Assert.Equal(2, (await LibraryAsync()).Docs.Single().OpenFeedback);

            // Anyone ticks it off (who and when is kept), and it can be reopened
            TaskActor someoneElse = new("other-user", "Sam", IsSupervisor: false, Now);
            Assert.True((await _docs.SetFeedbackDoneAsync(_test.Group.Id, wordsId, true, someoneElse)).Success);
            var feedback = await _docs.GetFeedbackAsync(_test.Group.Id, docId);
            DocFeedback done = feedback.Single(f => f.Id == wordsId);
            Assert.True(done.IsDone);
            Assert.Equal("Sam", done.DoneByName);
            Assert.Equal(("Step two", "Step one. ", "."), (done.Quote, done.QuotePrefix, done.QuoteSuffix));
            Assert.Equal("Add a title", feedback.Single(f => f.Quote == null).Text);
            Assert.Equal(1, (await LibraryAsync()).Docs.Single().OpenFeedback);
            Assert.True((await _docs.SetFeedbackDoneAsync(_test.Group.Id, wordsId, false, Me)).Success);
            Assert.Null((await _docs.GetFeedbackAsync(_test.Group.Id, docId)).Single(f => f.Id == wordsId).DoneByName);

            // Only whoever wrote it can change it; they or a supervisor can delete it
            Assert.False((await _docs.EditFeedbackAsync(_test.Group.Id, wordsId, "Changed", someoneElse)).Success);
            Assert.True((await _docs.EditFeedbackAsync(_test.Group.Id, wordsId, "Say which button to press", Me)).Success);
            Assert.False((await _docs.DeleteFeedbackAsync(_test.Group.Id, wordsId, someoneElse)).Success);
            Assert.True((await _docs.DeleteFeedbackAsync(_test.Group.Id, wordsId, Boss)).Success);
            Assert.Single(await _docs.GetFeedbackAsync(_test.Group.Id, docId));

            // Feedback goes with its file
            Assert.True((await _docs.DeleteAsync(_test.Group.Id, docId, isSupervisor: false)).Success);
            Assert.Empty(_test.Db.DocFeedback);
        }
    }
}
