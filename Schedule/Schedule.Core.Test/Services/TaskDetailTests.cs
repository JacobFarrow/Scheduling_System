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
    /// <summary>Inside a card on the Tasks board: its checklist, comments and history.</summary>
    public class TaskDetailTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(-7));

        // The test database marks everything as written by "unit-test-user"
        private static readonly TaskActor Supervisor = new("boss-user", "Windy", IsSupervisor: true, Now);
        private static readonly TaskActor Writer = new("unit-test-user", "Alex", IsSupervisor: false, Now);
        private static readonly TaskActor SomeoneElse = new("other-user", "Sam", IsSupervisor: false, Now);

        private readonly TestDatabase _test = new();
        private readonly TaskService _tasks;

        public TaskDetailTests()
        {
            _tasks = new TaskService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private async Task<int> AddCardAsync(string title = "Stock room")
        {
            var (result, id) = await _tasks.CreateAsync(_test.Group.Id,
                new TaskInput(title, StoryStyle.FreeText, "Tidy the stock room", null, null, null, null, null, []));
            Assert.True(result.Success, result.Error);
            return id;
        }

        private Task<TaskCard> GetAsync(int id) => _tasks.GetAsync(_test.Group.Id, id);

        // ---------- checklist ----------

        [Fact]
        public async Task Checklist_steps_are_added_in_order_and_ticked_off()
        {
            int id = await AddCardAsync();
            await _tasks.AddChecklistItemAsync(_test.Group.Id, id, "Clear the floor");
            await _tasks.AddChecklistItemAsync(_test.Group.Id, id, "Label the shelves");

            TaskCard card = await GetAsync(id);
            Assert.Equal(new[] { "Clear the floor", "Label the shelves" }, card.Checklist.Select(i => i.Text));

            await _tasks.SetChecklistItemDoneAsync(_test.Group.Id, card.Checklist[0].Id, true, Writer);

            TaskChecklistItem ticked = (await GetAsync(id)).Checklist[0];
            Assert.True(ticked.IsDone);
            Assert.Equal("Alex", ticked.DoneByName);
            Assert.Equal(Now, ticked.DoneOn);
        }

        [Fact]
        public async Task An_empty_step_is_refused()
        {
            int id = await AddCardAsync();
            Assert.False((await _tasks.AddChecklistItemAsync(_test.Group.Id, id, "   ")).Success);
        }

        [Fact]
        public async Task Deleting_a_step_closes_the_gap()
        {
            int id = await AddCardAsync();
            foreach (string step in new[] { "One", "Two", "Three" })
            {
                await _tasks.AddChecklistItemAsync(_test.Group.Id, id, step);
            }
            TaskCard card = await GetAsync(id);

            await _tasks.DeleteChecklistItemAsync(_test.Group.Id, card.Checklist[1].Id);

            card = await GetAsync(id);
            Assert.Equal(new[] { "One", "Three" }, card.Checklist.Select(i => i.Text));
            Assert.Equal(new[] { 0, 1 }, card.Checklist.Select(i => i.Position));
        }

        [Fact]
        public async Task A_finished_card_s_checklist_cannot_be_changed()
        {
            int id = await AddCardAsync();
            await _tasks.AddChecklistItemAsync(_test.Group.Id, id, "Step");
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(id);
            await _tasks.ApproveWorkAsync(_test.Group.Id, id, Supervisor);
            int stepId = (await GetAsync(id)).Checklist[0].Id;

            Assert.False((await _tasks.AddChecklistItemAsync(_test.Group.Id, id, "Another")).Success);
            Assert.False((await _tasks.SetChecklistItemDoneAsync(_test.Group.Id, stepId, true, Writer)).Success);
        }

        // ---------- comments ----------

        [Fact]
        public async Task Comments_are_kept_in_order()
        {
            int id = await AddCardAsync();
            await _tasks.AddCommentAsync(_test.Group.Id, id, "Started on this");
            await _tasks.AddCommentAsync(_test.Group.Id, id, "Halfway there");

            Assert.Equal(new[] { "Started on this", "Halfway there" }, (await GetAsync(id)).Comments.Select(c => c.Text));
            Assert.False((await _tasks.AddCommentAsync(_test.Group.Id, id, " ")).Success);
        }

        [Fact]
        public async Task Only_the_writer_or_a_supervisor_can_delete_a_comment()
        {
            int id = await AddCardAsync();
            await _tasks.AddCommentAsync(_test.Group.Id, id, "Mine");
            await _tasks.AddCommentAsync(_test.Group.Id, id, "Also mine");
            TaskCard card = await GetAsync(id);

            Assert.False((await _tasks.DeleteCommentAsync(_test.Group.Id, card.Comments[0].Id, SomeoneElse)).Success);
            Assert.True((await _tasks.DeleteCommentAsync(_test.Group.Id, card.Comments[0].Id, Writer)).Success);
            Assert.True((await _tasks.DeleteCommentAsync(_test.Group.Id, card.Comments[1].Id, Supervisor)).Success);
            Assert.Empty((await GetAsync(id)).Comments);
        }

        [Fact]
        public async Task Sending_back_adds_the_note_to_the_comments()
        {
            int id = await AddCardAsync();
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(id);

            await _tasks.SendBackAsync(_test.Group.Id, id, "Label the top shelves too", Supervisor);

            TaskComment note = Assert.Single((await GetAsync(id)).Comments);
            Assert.Equal("Label the top shelves too", note.Text);
            Assert.True(note.IsSendBack);
        }

        // ---------- history ----------

        [Fact]
        public async Task The_history_records_what_happened()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            int id = await AddCardAsync();
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Supervisor);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.ThisSprint, 0);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.ThisSprint, 0); // reordering isn't recorded
            await _tasks.PickUpAsync(_test.Group.Id, id, alex.Id);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(id);
            await _tasks.ApproveWorkAsync(_test.Group.Id, id, Supervisor);

            Assert.Equal(new[]
            {
                "Wrote the card",
                "Approved the story and moved it to This sprint",
                "Picked it up",
                "Moved it from This sprint to Review",
                "Approved it as finished"
            }, (await GetAsync(id)).History.Select(e => e.Text));
        }

        [Fact]
        public async Task Changes_say_what_changed()
        {
            int id = await AddCardAsync();

            await _tasks.UpdateAsync(_test.Group.Id, id,
                new TaskInput("Stock room", StoryStyle.FreeText, "Tidy and label the stock room", null, null, null,
                    TaskPriority.High, null, []));
            await _tasks.UpdateAsync(_test.Group.Id, id,
                new TaskInput("Stock room", StoryStyle.FreeText, "Tidy and label the stock room", null, null, null,
                    TaskPriority.High, null, [])); // nothing changed: nothing recorded

            Assert.Equal(new[] { "Wrote the card", "Changed the story and the priority" },
                (await GetAsync(id)).History.Select(e => e.Text));
        }

        [Fact]
        public async Task Deleting_a_card_deletes_its_checklist_comments_and_history()
        {
            int id = await AddCardAsync();
            await _tasks.AddChecklistItemAsync(_test.Group.Id, id, "Step");
            await _tasks.AddCommentAsync(_test.Group.Id, id, "A comment");

            Assert.True((await _tasks.DeleteAsync(_test.Group.Id, id, Supervisor)).Success);

            Assert.Empty(await _test.Db.TaskChecklistItems.ToListAsync());
            Assert.Empty(await _test.Db.TaskComments.ToListAsync());
            Assert.Empty(await _test.Db.TaskEvents.ToListAsync());
        }

        [Fact]
        public async Task Another_group_cannot_change_the_card_s_details()
        {
            Group other = await _test.AddGroupAsync("Other");
            int id = await AddCardAsync();
            await _tasks.AddChecklistItemAsync(_test.Group.Id, id, "Step");
            int stepId = (await GetAsync(id)).Checklist[0].Id;

            Assert.False((await _tasks.AddCommentAsync(other.Id, id, "Hello")).Success);
            Assert.False((await _tasks.AddChecklistItemAsync(other.Id, id, "Sneaky")).Success);
            Assert.False((await _tasks.SetChecklistItemDoneAsync(other.Id, stepId, true, Supervisor)).Success);
        }
    }
}
