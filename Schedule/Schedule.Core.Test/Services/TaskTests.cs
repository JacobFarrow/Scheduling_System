using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>The Tasks board: cards, their stories, and the rules for moving them.</summary>
    public class TaskTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(-7));

        // The test database marks everything as written by "unit-test-user"
        private static readonly TaskActor Supervisor = new("boss-user", "Windy", IsSupervisor: true, Now);
        private static readonly TaskActor Writer = new("unit-test-user", "Alex", IsSupervisor: false, Now);
        private static readonly TaskActor SomeoneElse = new("other-user", "Sam", IsSupervisor: false, Now);

        private readonly TestDatabase _test = new();
        private readonly TaskService _tasks;

        public TaskTests()
        {
            _tasks = new TaskService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private static TaskInput Card(string title, string story = "Tidy the stock room", params int[] people) =>
            new(title, StoryStyle.FreeText, story, null, null, null, null, null, people);

        private async Task<int> AddAsync(string title, string story = "Tidy the stock room", params int[] people)
        {
            var (result, id) = await _tasks.CreateAsync(_test.Group.Id, Card(title, story, people));
            Assert.True(result.Success, result.Error);
            return id;
        }

        private async Task<TaskCard> GetAsync(int id) => await _tasks.GetAsync(_test.Group.Id, id);

        [Fact]
        public async Task A_card_link_finds_the_cards_group()
        {
            int id = await AddAsync("Stock room");
            Assert.Equal(_test.Group.Id, await _tasks.GetGroupIdAsync(id));
            Assert.Null(await _tasks.GetGroupIdAsync(id + 999));
        }

        // ---------- approving by moving, and undoing approvals ----------

        [Fact]
        public async Task A_supervisor_moving_a_card_out_of_the_Backlog_approves_its_story()
        {
            int id = await AddAsync("Stock room");

            Assert.False((await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.ThisSprint, 0, Writer)).Success);
            Assert.False((await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.ThisSprint, 0)).Success);
            Assert.True((await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.ThisSprint, 0, Supervisor)).Success);

            TaskCard card = await GetAsync(id);
            Assert.True(card.IsApproved);
            Assert.Equal("Windy", card.ApprovedByName);
            Assert.Equal(TaskColumn.ThisSprint, card.Column);
            Assert.Contains(card.History, e => e.Text == "Approved the story by moving it from Backlog to This sprint");
        }

        [Fact]
        public async Task A_supervisor_can_undo_an_approval_before_work_starts()
        {
            int id = await AddAsync("Stock room");
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.ThisSprint, 0, Writer);

            Assert.False((await _tasks.UnapproveStoryAsync(_test.Group.Id, id, Writer)).Success);
            Assert.True((await _tasks.UnapproveStoryAsync(_test.Group.Id, id, Supervisor)).Success);

            TaskCard card = await GetAsync(id);
            Assert.False(card.IsApproved);
            Assert.Null(card.ApprovedByName);
            Assert.Equal(TaskColumn.Backlog, card.Column); // unapproved stories can't be in the sprint
            Assert.Contains(card.History, e => e.Text.StartsWith("Undid the story's approval"));
        }

        [Fact]
        public async Task An_approval_cant_be_undone_once_work_has_started()
        {
            int id = await AddAsync("Stock room");
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.InProgress, 0, Writer);

            Assert.False((await _tasks.UnapproveStoryAsync(_test.Group.Id, id, Supervisor)).Success);
            Assert.True((await GetAsync(id)).IsApproved);
        }

        [Fact]
        public async Task New_cards_go_to_the_bottom_of_the_backlog_unapproved()
        {
            int first = await AddAsync("First");
            int second = await AddAsync("Second");

            TaskCard card = await GetAsync(second);
            Assert.Equal(TaskColumn.Backlog, card.Column);
            Assert.False(card.IsApproved);
            Assert.Equal(0, (await GetAsync(first)).Position);
            Assert.Equal(1, card.Position);
        }

        [Fact]
        public async Task A_card_needs_a_title()
        {
            var (result, _) = await _tasks.CreateAsync(_test.Group.Id, Card("  "));
            Assert.False(result.Success);
        }

        [Fact]
        public async Task An_unapproved_card_cannot_leave_the_backlog()
        {
            int id = await AddAsync("Stock room");

            Result result = await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.ThisSprint, 0);

            Assert.False(result.Success);
            Assert.Equal(TaskColumn.Backlog, (await GetAsync(id)).Column);
        }

        [Fact]
        public async Task Only_a_supervisor_can_approve_a_story()
        {
            int id = await AddAsync("Stock room");

            Assert.False((await _tasks.ApproveStoryAsync(_test.Group.Id, id, Writer)).Success);
            Assert.True((await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor)).Success);

            TaskCard card = await GetAsync(id);
            Assert.True(card.IsApproved);
            Assert.Equal("Windy", card.ApprovedByName);
            Assert.True((await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.ThisSprint, 0)).Success);
        }

        [Fact]
        public async Task Every_card_needs_its_story()
        {
            var (noStory, _) = await _tasks.CreateAsync(_test.Group.Id, Card("Just a title", ""));
            Assert.False(noStory.Success);

            // The who/what/why template needs all three parts
            var (partTemplate, _) = await _tasks.CreateAsync(_test.Group.Id,
                new TaskInput("Templated", StoryStyle.WhoWhatWhy, null, "supervisor", "a tidy stock room", null, null, null, []));
            Assert.False(partTemplate.Success);

            // ...and the story can't be taken away later
            int id = await AddAsync("Stock room");
            Assert.False((await _tasks.UpdateAsync(_test.Group.Id, id, Card("Stock room", "  "))).Success);
            Assert.Equal("Tidy the stock room", (await GetAsync(id)).Story);
        }

        [Fact]
        public async Task Changing_an_approved_story_keeps_it_approved()
        {
            int id = await AddAsync("Stock room");
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor);

            await _tasks.UpdateAsync(_test.Group.Id, id, Card("Stock room", "Tidy and label the stock room"));

            TaskCard card = await GetAsync(id);
            Assert.True(card.IsApproved);
            Assert.Equal("Tidy and label the stock room", card.Story);
        }

        [Fact]
        public async Task Moving_reorders_both_columns_without_gaps()
        {
            int a = await AddAsync("A");
            int b = await AddAsync("B");
            int c = await AddAsync("C");
            foreach (int id in new[] { a, b, c })
            {
                await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor);
            }

            await _tasks.MoveAsync(_test.Group.Id, a, TaskColumn.InProgress, 0);
            await _tasks.MoveAsync(_test.Group.Id, c, TaskColumn.InProgress, 0); // on top of A

            var board = await _tasks.GetBoardAsync(_test.Group.Id);
            // Approving moved all three into This sprint; B is the one left there
            Assert.Equal(new[] { "B" }, board.Where(t => t.Column == TaskColumn.ThisSprint).Select(t => t.Title));
            Assert.Equal(0, board.Single(t => t.Title == "B").Position);
            Assert.Equal(new[] { "C", "A" }, board.Where(t => t.Column == TaskColumn.InProgress).OrderBy(t => t.Position).Select(t => t.Title));
        }

        [Fact]
        public async Task Picking_up_and_leaving_a_card()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Employee sam = await _test.AddEmployeeAsync("Sam");
            int id = await AddAsync("Stock room", people: alex.Id);

            await _tasks.PickUpAsync(_test.Group.Id, id, sam.Id);
            await _tasks.PickUpAsync(_test.Group.Id, id, sam.Id); // twice does nothing
            Assert.Equal(2, (await GetAsync(id)).People.Count);

            await _tasks.LeaveAsync(_test.Group.Id, id, alex.Id);
            Assert.Equal(sam.Id, Assert.Single((await GetAsync(id)).People).EmployeeId);
        }

        [Fact]
        public async Task People_from_another_group_cannot_be_put_on_a_card()
        {
            Group other = await _test.AddGroupAsync("Other");
            Employee stranger = await _test.AddEmployeeAsync("Stranger", group: other);

            int id = await AddAsync("Stock room", people: stranger.Id);

            Assert.Empty((await GetAsync(id)).People);
            Assert.False((await _tasks.PickUpAsync(_test.Group.Id, id, stranger.Id)).Success);
        }

        private async Task<int> InReviewAsync(string title)
        {
            int id = await AddAsync(title);
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(id);
            return id;
        }

        [Fact]
        public async Task Approving_finished_work_moves_it_to_the_archive()
        {
            int id = await InReviewAsync("Stock room");

            Assert.False((await _tasks.ApproveWorkAsync(_test.Group.Id, id, Writer)).Success);
            Assert.True((await _tasks.ApproveWorkAsync(_test.Group.Id, id, Supervisor)).Success);

            Assert.Empty(await _tasks.GetBoardAsync(_test.Group.Id));
            TaskCard done = Assert.Single(await _tasks.GetArchiveAsync(_test.Group.Id));
            Assert.Equal(Now, done.CompletedOn);
            Assert.Equal("Windy", done.CompletedByName);
        }

        [Fact]
        public async Task Cards_cannot_be_dragged_into_the_archive()
        {
            int id = await AddAsync("Stock room");
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor);

            Assert.False((await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Done, 0)).Success);
        }

        [Fact]
        public async Task Sending_back_needs_a_note_and_goes_to_work_in_progress()
        {
            int id = await InReviewAsync("Stock room");

            Assert.False((await _tasks.SendBackAsync(_test.Group.Id, id, "  ", Supervisor)).Success);
            Assert.False((await _tasks.SendBackAsync(_test.Group.Id, id, "Label the shelves too", Writer)).Success);
            Assert.True((await _tasks.SendBackAsync(_test.Group.Id, id, "Label the shelves too", Supervisor)).Success);

            TaskCard card = await GetAsync(id);
            Assert.Equal(TaskColumn.InProgress, card.Column);
            Assert.Equal("Label the shelves too", card.SentBackNote);
            Assert.Equal("Windy", card.SentBackByName);
        }

        [Fact]
        public async Task The_archive_can_be_searched_and_cards_put_back()
        {
            int stock = await InReviewAsync("Stock room");
            int phones = await InReviewAsync("Phone list");
            await _tasks.ApproveWorkAsync(_test.Group.Id, stock, Supervisor);
            await _tasks.ApproveWorkAsync(_test.Group.Id, phones, Supervisor);

            Assert.Equal("Phone list", Assert.Single(await _tasks.GetArchiveAsync(_test.Group.Id, "phone")).Title);

            Assert.True((await _tasks.RestoreAsync(_test.Group.Id, stock, Supervisor)).Success);
            TaskCard back = await GetAsync(stock);
            Assert.Equal(TaskColumn.Backlog, back.Column);
            Assert.Null(back.CompletedOn);
        }

        [Fact]
        public async Task Only_the_writer_or_a_supervisor_can_delete_a_card()
        {
            int mine = await AddAsync("Mine");
            int other = await AddAsync("Other");

            Assert.False((await _tasks.DeleteAsync(_test.Group.Id, mine, SomeoneElse)).Success);
            Assert.True((await _tasks.DeleteAsync(_test.Group.Id, mine, Writer)).Success);
            Assert.True((await _tasks.DeleteAsync(_test.Group.Id, other, Supervisor)).Success);
            Assert.Empty(await _test.Db.TaskCards.ToListAsync());
        }

        [Fact]
        public async Task Another_group_cannot_touch_the_card()
        {
            Group other = await _test.AddGroupAsync("Other");
            int id = await AddAsync("Ours");

            Assert.Null(await _tasks.GetAsync(other.Id, id));
            Assert.False((await _tasks.ApproveStoryAsync(other.Id, id, Supervisor)).Success);
            Assert.False((await _tasks.DeleteAsync(other.Id, id, Supervisor)).Success);
        }

        [Theory]
        [InlineData("supervisor", "As a supervisor, I want clean shelves, so that we find things")]
        [InlineData("employee", "As an employee, I want clean shelves, so that we find things")]
        [InlineData("the front desk", "As the front desk, I want clean shelves, so that we find things")]
        public void The_template_reads_as_a_sentence(string who, string expected)
        {
            var card = new TaskCard { StoryStyle = StoryStyle.WhoWhatWhy, Who = who, What = "clean shelves", Why = "we find things" };
            Assert.Equal(expected, TaskService.StoryText(card));
        }

        [Fact]
        public async Task Deleting_the_group_deletes_its_cards()
        {
            Group doomed = await _test.AddGroupAsync("Doomed");
            Employee alex = await _test.AddEmployeeAsync("Alex", group: doomed);
            await _tasks.CreateAsync(doomed.Id, Card("Their card", people: alex.Id));

            await new GroupService(_test.Factory).DeleteAsync(doomed.Id);

            Assert.Empty(await _test.Db.TaskCards.ToListAsync());
            Assert.Empty(await _test.Db.TaskCardPeople.ToListAsync());
        }
    }
}
