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
    /// <summary>The bell: who gets told what, @mentions, and never being told about your own actions.</summary>
    public class NotificationTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 23, 10, 0, 0, TimeSpan.FromHours(-7));

        // The test database marks everything as done by "unit-test-user"
        private const string ActorUserId = "unit-test-user";
        private static readonly TaskActor Boss = new(ActorUserId, "Windy", IsSupervisor: true, Now);

        private readonly TestDatabase _test = new();
        private readonly TaskService _tasks;
        private readonly NotificationService _notifications;

        public NotificationTests()
        {
            _tasks = new TaskService(_test.Factory);
            _notifications = new NotificationService(_test.Factory, new UnitTestClock());
        }

        public void Dispose() => _test.Dispose();

        /// <summary>The person doing everything in these tests (signed in as "unit-test-user").</summary>
        private async Task<Employee> MeAsync(bool isBoss = false)
        {
            Employee me = await _test.AddEmployeeAsync("Windy Weather", isBoss);
            me.UserId = ActorUserId;
            _test.Db.Employees.Update(me);
            await _test.Db.SaveChangesAsync();
            return me;
        }

        private async Task<int> CardAsync(IReadOnlyCollection<int> people, string title = "Fix the login page")
        {
            var (result, id) = await _tasks.CreateAsync(_test.Group.Id,
                new TaskInput(title, StoryStyle.FreeText, "Story", null, null, null, null, null, people));
            Assert.True(result.Success, result.Error);
            return id;
        }

        private async Task<List<Notification>> ForAsync(Employee e) => await _notifications.GetAsync(e.Id);

        [Fact]
        public async Task Putting_someone_on_a_card_tells_them_and_supervisors_hear_about_new_cards()
        {
            Employee me = await MeAsync();
            Employee alex = await _test.AddEmployeeAsync("Alex Morgan");
            Employee boss = await _test.AddEmployeeAsync("Ruben Dawagne", isBoss: true);

            int id = await CardAsync([me.Id, alex.Id]);

            Notification assigned = Assert.Single(await ForAsync(alex));
            Assert.Equal(NotificationKind.Assigned, assigned.Kind);
            Assert.Equal("put you on “Fix the login page”", assigned.Text);
            Assert.Equal($"board?card={id}", assigned.Link);
            Assert.Equal(NotificationKind.NeedsApproval, Assert.Single(await ForAsync(boss)).Kind);
            Assert.Empty(await ForAsync(me)); // never about what you did yourself
        }

        [Fact]
        public async Task Comments_tell_the_people_on_the_card_and_mentions_tell_who_was_mentioned()
        {
            await MeAsync();
            Employee alex = await _test.AddEmployeeAsync("Alex Morgan");
            Employee sam = await _test.AddEmployeeAsync("Sam Rivera");
            Employee priya = await _test.AddEmployeeAsync("Priya Patel");
            int id = await CardAsync([alex.Id]);

            await _tasks.AddCommentAsync(_test.Group.Id, id, "@sam can you check this with @Alex?");

            List<Notification> forAlex = await ForAsync(alex);
            Assert.Equal(NotificationKind.Mention, forAlex[0].Kind); // mentioned, so not also "commented"
            Assert.Equal(2, forAlex.Count);                          // plus "put you on" from the start
            Notification forSam = Assert.Single(await ForAsync(sam));
            Assert.Equal("mentioned you on “Fix the login page”", forSam.Text);
            Assert.Equal("@sam can you check this with @Alex?", forSam.Detail);
            Assert.Empty(await ForAsync(priya));
        }

        [Fact]
        public async Task Mentions_match_first_names_or_full_names_and_ignore_email_addresses()
        {
            await MeAsync();
            Employee alexM = await _test.AddEmployeeAsync("Alex Morgan");
            Employee alexK = await _test.AddEmployeeAsync("Alex Kim");
            Employee sam = await _test.AddEmployeeAsync("Sam Rivera");
            int id = await CardAsync([]);

            await _tasks.AddCommentAsync(_test.Group.Id, id, "Thanks @Alex.Kim! (cc sam@example.com)");

            Assert.Single(await ForAsync(alexK));
            Assert.Empty(await ForAsync(alexM));
            Assert.Empty(await ForAsync(sam));
            Assert.Equal("@Alex.Kim", Notify.HandleFor("Alex Kim", ["Alex Kim", "Alex Morgan", "Sam Rivera"]));
            Assert.Equal("@Sam", Notify.HandleFor("Sam Rivera", ["Alex Kim", "Alex Morgan", "Sam Rivera"]));
        }

        [Fact]
        public async Task Review_send_back_and_finishing_tell_the_right_people()
        {
            await MeAsync(isBoss: true);
            Employee alex = await _test.AddEmployeeAsync("Alex Morgan");
            Employee otherBoss = await _test.AddEmployeeAsync("Ruben Dawagne", isBoss: true);
            int id = await CardAsync([alex.Id]);
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Boss);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0);
            await _tasks.SendBackAsync(_test.Group.Id, id, "Needs a test", Boss);
            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0);
            await _test.ReadyForSupervisorAsync(id);
            await _tasks.ApproveWorkAsync(_test.Group.Id, id, Boss);

            List<NotificationKind> alexHeard = (await ForAsync(alex)).Select(n => n.Kind).Reverse().ToList();
            Assert.Equal(new[] { NotificationKind.Assigned, NotificationKind.Approved, NotificationKind.SentBack, NotificationKind.Finished }, alexHeard);
            Assert.Equal("Needs a test", (await ForAsync(alex)).Single(n => n.Kind == NotificationKind.SentBack).Detail);
            Assert.Equal(2, (await ForAsync(otherBoss)).Count(n => n.Kind == NotificationKind.ReadyForReview));
        }

        [Fact]
        public async Task Moving_to_Review_names_the_documents_to_look_at()
        {
            await MeAsync(isBoss: true);
            Employee otherBoss = await _test.AddEmployeeAsync("Ruben Dawagne", isBoss: true);
            int id = await CardAsync([]);
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, Boss);
            await _tasks.AddFileAsync(_test.Group.Id, id, new NewFile("Login guide.html", [1, 2, 3]));

            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0);

            Notification ready = (await ForAsync(otherBoss)).First(n => n.Kind == NotificationKind.ReadyForReview);
            Assert.Equal("Document: Login guide.html", ready.Detail);
        }

        [Fact]
        public async Task Supervisors_review_list_has_work_in_Review_first_then_stories_to_approve()
        {
            await MeAsync(isBoss: true);
            int story = await CardAsync([], "New idea");
            int work = await CardAsync([], "Login guide");
            await _tasks.ApproveStoryAsync(_test.Group.Id, work, Boss);
            await _tasks.AddFileAsync(_test.Group.Id, work, new NewFile("guide.html", [1]));
            await _tasks.MoveAsync(_test.Group.Id, work, TaskColumn.Review, 0);

            // Work only reaches the supervisors' list once its peer and team reviews are done
            Assert.Equal(new[] { story }, (await _tasks.GetReviewQueueAsync(_test.Group.Id)).Select(r => r.Card.Id));
            await _test.ReadyForSupervisorAsync(work);

            List<ReviewItem> queue = await _tasks.GetReviewQueueAsync(_test.Group.Id);

            Assert.Equal(new[] { work, story }, queue.Select(r => r.Card.Id));
            Assert.Equal(ReviewKind.Work, queue[0].Kind);
            Assert.Equal(1, queue[0].Documents);
            Assert.Equal(ReviewKind.Story, queue[1].Kind);

            await _tasks.ApproveWorkAsync(_test.Group.Id, work, Boss);
            await _tasks.ApproveStoryAsync(_test.Group.Id, story, Boss);
            Assert.Empty(await _tasks.GetReviewQueueAsync(_test.Group.Id));
        }

        [Fact]
        public async Task Meeting_invites_tell_the_people_invited()
        {
            await MeAsync();
            Employee alex = await _test.AddEmployeeAsync("Alex Morgan");
            var meetings = new MeetingService(_test.Factory);

            await meetings.CreateAsync(_test.Group.Id, new MeetingInput("Sprint planning", "", "", MeetingType.Meeting,
                new DateOnly(2026, 11, 25), new TimeOnly(10, 0), new TimeOnly(11, 0), [alex.Id]));

            Notification invite = Assert.Single(await ForAsync(alex));
            Assert.Equal("invited you to “Sprint planning” on Wed, Nov 25 at 10 AM", invite.Text);
            Assert.Equal("my-schedule?date=2026-11-25", invite.Link);
        }

        [Fact]
        public async Task Spiritual_thoughts_tell_everyone_and_notes_can_mention_people()
        {
            Employee me = await MeAsync();
            Employee alex = await _test.AddEmployeeAsync("Alex Morgan");
            var thoughts = new SpiritualThoughtService(_test.Factory);
            var monday = new DateOnly(2026, 11, 23);

            await thoughts.SaveAsync(_test.Group.Id, monday, new ThoughtInput("Be kind", "Serve someone", null), ActorUserId, false);
            await thoughts.SaveAsync(_test.Group.Id, monday, new ThoughtInput("Be kind!", "Serve someone", null), ActorUserId, false);
            SpiritualThought week = await thoughts.GetWeekAsync(_test.Group.Id, monday);
            await thoughts.AddResponseAsync(_test.Group.Id, week.Id, me.Id, "Helped @Alex with boxes");

            List<Notification> forAlex = await ForAsync(alex);
            Assert.Equal(2, forAlex.Count); // posted (only once, not again when changed) + mentioned
            Assert.Contains(forAlex, n => n.Kind == NotificationKind.SpiritualThought);
            Assert.Contains(forAlex, n => n.Kind == NotificationKind.Mention);
        }

        [Fact]
        public async Task Reading_marks_them_and_only_your_own_can_be_marked()
        {
            await MeAsync();
            Employee alex = await _test.AddEmployeeAsync("Alex Morgan");
            Employee sam = await _test.AddEmployeeAsync("Sam Rivera");
            await CardAsync([alex.Id], "One");
            await CardAsync([alex.Id], "Two");
            Assert.Equal(2, await _notifications.UnreadCountAsync(alex.Id));

            int first = (await ForAsync(alex))[0].Id;
            await _notifications.MarkReadAsync(sam.Id, first); // not Sam's
            Assert.Equal(2, await _notifications.UnreadCountAsync(alex.Id));

            await _notifications.MarkReadAsync(alex.Id, first);
            Assert.Equal(1, await _notifications.UnreadCountAsync(alex.Id));

            await _notifications.MarkAllReadAsync(alex.Id);
            Assert.Equal(0, await _notifications.UnreadCountAsync(alex.Id));
            Assert.Equal(2, (await ForAsync(alex)).Count); // still there to look back on
        }
    }
}
