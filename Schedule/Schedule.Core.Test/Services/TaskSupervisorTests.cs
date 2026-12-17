using System;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Supervisors on the Tasks board: cards without a story, card supervisors, and their list of what to do.</summary>
    public class TaskSupervisorTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(-7));

        private readonly TestDatabase _test = new();
        private readonly TaskService _tasks;
        private readonly NotificationService _notifications;

        public TaskSupervisorTests()
        {
            _tasks = new TaskService(_test.Factory);
            _notifications = new NotificationService(_test.Factory, new UnitTestClock());
        }

        public void Dispose() => _test.Dispose();

        private static TaskInput Card(string title, string story = "A story", params int[] people) =>
            new(title, StoryStyle.FreeText, story, null, null, null, null, null, people);

        private static TaskActor As(Employee e) => new(e.UserId, e.Name, e.IsBoss, Now);

        [Fact]
        public async Task Supervisors_can_write_a_card_without_a_story_but_others_cant()
        {
            Assert.True((await _tasks.CreateAsync(_test.Group.Id, Card("Idea", ""), bySupervisor: true)).Result.Success);
            Assert.False((await _tasks.CreateAsync(_test.Group.Id, Card("Idea", ""))).Result.Success);
        }

        [Fact]
        public async Task A_card_without_a_story_cant_be_approved_until_someone_writes_one_and_its_supervisor_hears()
        {
            Employee ruben = await _test.AddEmployeeAsync("Ruben Dawagne", isBoss: true);
            Employee kathy = await _test.AddEmployeeAsync("Kathy Hansen", isBoss: true);
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id, Card("Idea", ""), bySupervisor: true);
            await _tasks.SetSupervisorAsync(_test.Group.Id, id, ruben.Id, As(ruben));

            Assert.False((await _tasks.ApproveStoryAsync(_test.Group.Id, id, As(ruben))).Success);

            // Someone picks it up and writes the story: the card's supervisor (only) hears it's ready
            Assert.False((await _tasks.UpdateAsync(_test.Group.Id, id, Card("Idea", " "))).Success);
            Assert.True((await _tasks.UpdateAsync(_test.Group.Id, id, Card("Idea", "As a developer I want..."))).Success);
            Assert.Contains(await _notifications.GetAsync(ruben.Id), n => n.Kind == NotificationKind.NeedsApproval);
            Assert.DoesNotContain(await _notifications.GetAsync(kathy.Id), n => n.Kind == NotificationKind.NeedsApproval);

            Assert.True((await _tasks.ApproveStoryAsync(_test.Group.Id, id, As(ruben))).Success);
        }

        [Fact]
        public async Task Approving_a_story_moves_the_card_to_This_sprint()
        {
            Employee ruben = await _test.AddEmployeeAsync("Ruben Dawagne", isBoss: true);
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id, Card("Guide"));

            await _tasks.ApproveStoryAsync(_test.Group.Id, id, As(ruben));

            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);
            Assert.True(card.IsApproved);
            Assert.Equal(TaskColumn.ThisSprint, card.Column);
        }

        [Fact]
        public async Task Supervisors_set_themselves_as_a_cards_supervisor_and_arent_put_on_cards()
        {
            Employee ruben = await _test.AddEmployeeAsync("Ruben Dawagne", isBoss: true);
            Employee kathy = await _test.AddEmployeeAsync("Kathy Hansen", isBoss: true);
            Employee alex = await _test.AddEmployeeAsync("Alex Morgan");
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id, Card("Guide", "A story", ruben.Id, alex.Id));

            TaskCard card = await _tasks.GetAsync(_test.Group.Id, id);
            Assert.Equal(new[] { alex.Id }, card.People.Select(p => p.EmployeeId)); // Ruben was left out
            Assert.False((await _tasks.PickUpAsync(_test.Group.Id, id, ruben.Id)).Success);

            Assert.False((await _tasks.SetSupervisorAsync(_test.Group.Id, id, alex.Id, As(ruben))).Success); // not a supervisor
            Assert.False((await _tasks.SetSupervisorAsync(_test.Group.Id, id, ruben.Id, As(alex))).Success); // not by a supervisor
            Assert.True((await _tasks.SetSupervisorAsync(_test.Group.Id, id, ruben.Id, As(ruben))).Success);
            Assert.Equal("Ruben Dawagne", (await _tasks.GetAsync(_test.Group.Id, id)).Supervisor.Name);

            Assert.True((await _tasks.SetSupervisorAsync(_test.Group.Id, id, kathy.Id, As(kathy))).Success);
            card = await _tasks.GetAsync(_test.Group.Id, id);
            Assert.Equal(kathy.Id, card.SupervisorId);
            Assert.Contains(card.History, e => e.Text == "Became the card's supervisor, taking over from Ruben Dawagne");

            Assert.True((await _tasks.SetSupervisorAsync(_test.Group.Id, id, null, As(kathy))).Success);
            Assert.Null((await _tasks.GetAsync(_test.Group.Id, id)).SupervisorId);
        }

        [Fact]
        public async Task A_supervisors_list_has_their_cards_and_unclaimed_ones_but_not_other_supervisors()
        {
            Employee ruben = await _test.AddEmployeeAsync("Ruben Dawagne", isBoss: true);
            Employee kathy = await _test.AddEmployeeAsync("Kathy Hansen", isBoss: true);
            var (_, rubens) = await _tasks.CreateAsync(_test.Group.Id, Card("Ruben's"));
            var (_, kathys) = await _tasks.CreateAsync(_test.Group.Id, Card("Kathy's"));
            var (_, nobodys) = await _tasks.CreateAsync(_test.Group.Id, Card("Nobody's"));
            var (_, noStory) = await _tasks.CreateAsync(_test.Group.Id, Card("No story yet", ""), bySupervisor: true);
            await _tasks.SetSupervisorAsync(_test.Group.Id, rubens, ruben.Id, As(ruben));
            await _tasks.SetSupervisorAsync(_test.Group.Id, kathys, kathy.Id, As(kathy));

            var forRuben = await _tasks.GetReviewQueueAsync(_test.Group.Id, ruben.Id, includeNeedsStory: true);
            Assert.Equal(new[] { rubens, nobodys, noStory }.OrderBy(i => i), forRuben.Select(r => r.Card.Id).OrderBy(i => i));
            Assert.Equal(ReviewKind.NeedsStory, forRuben.Single(r => r.Card.Id == noStory).Kind);

            // Everyone's, and without the ones still waiting for a story (as on Home)
            var all = await _tasks.GetReviewQueueAsync(_test.Group.Id);
            Assert.Equal(3, all.Count);
            Assert.DoesNotContain(all, r => r.Kind == ReviewKind.NeedsStory);
        }

        [Fact]
        public async Task Reaching_supervisor_review_tells_the_cards_supervisor_only()
        {
            Employee ruben = await _test.AddEmployeeAsync("Ruben Dawagne", isBoss: true);
            Employee kathy = await _test.AddEmployeeAsync("Kathy Hansen", isBoss: true);
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id, Card("Guide"));
            await _tasks.SetSupervisorAsync(_test.Group.Id, id, ruben.Id, As(ruben));
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, As(ruben));

            Employee ana = await _test.AddEmployeeAsync("Ana");
            Employee ben = await _test.AddEmployeeAsync("Ben");
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0);
            await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(ana));
            await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(ben));

            Assert.Contains(await _notifications.GetAsync(ruben.Id), n => n.Kind == NotificationKind.ReadyForReview && n.Text.Contains("supervisor review"));
            Assert.DoesNotContain(await _notifications.GetAsync(kathy.Id), n => n.Text.Contains("supervisor review"));
        }
    }
}
