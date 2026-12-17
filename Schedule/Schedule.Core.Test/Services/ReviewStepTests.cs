using System;
using System.Collections.Generic;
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
    /// <summary>
    /// The three review steps in Review: a peer (same team as the people on the card), then someone from another team,
    /// then a supervisor, whose approval finishes the card. Only supervisors send cards back.
    /// </summary>
    public class ReviewStepTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2026, 12, 17, 10, 0, 0, TimeSpan.FromHours(-7));

        private readonly TestDatabase _test = new();
        private readonly TaskService _tasks;
        private readonly TeamService _teams;
        private readonly NotificationService _notifications;

        // Ana works on the card. Ben is in her team (a peer), Cal is in another team, Dee isn't in a team, Sue supervises.
        private Employee _ana = default!, _ben = default!, _cal = default!, _dee = default!, _sue = default!;

        public ReviewStepTests()
        {
            _tasks = new TaskService(_test.Factory);
            _teams = new TeamService(_test.Factory);
            _notifications = new NotificationService(_test.Factory, new UnitTestClock());
        }

        public void Dispose() => _test.Dispose();

        private static TaskActor As(Employee e) => new(e.UserId, e.Name, e.IsBoss, Now);

        private async Task<int> CardInReviewAsync(bool withTeams = true)
        {
            _ana = await _test.AddEmployeeAsync("Ana");
            _ben = await _test.AddEmployeeAsync("Ben");
            _cal = await _test.AddEmployeeAsync("Cal");
            _dee = await _test.AddEmployeeAsync("Dee");
            _sue = await _test.AddEmployeeAsync("Sue", isBoss: true);
            if (withTeams)
            {
                var (_, night) = await _teams.AddAsync(_test.Group.Id, "Night crew", null);
                var (_, day) = await _teams.AddAsync(_test.Group.Id, "Day crew", null);
                await _teams.AssignAsync(_test.Group.Id, _ana.Id, night);
                await _teams.AssignAsync(_test.Group.Id, _ben.Id, night);
                await _teams.AssignAsync(_test.Group.Id, _cal.Id, day);
            }

            var (_, id) = await _tasks.CreateAsync(_test.Group.Id,
                new TaskInput("Login guide", StoryStyle.FreeText, "A story", null, null, null, null, null, [_ana.Id]));
            await _tasks.ApproveStoryAsync(_test.Group.Id, id, As(_sue));
            Assert.True((await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0, As(_ana))).Success);
            return id;
        }

        private async Task<TaskCard> CardAsync(int id) => await _test.Db.TaskCards.SingleAsync(t => t.Id == id);

        private async Task<bool> WasAskedAsync(Employee e, string step) =>
            (await _notifications.GetAsync(e.Id)).Any(n => n.Kind == NotificationKind.ReadyForReview && n.Text.Contains(step));

        [Fact]
        public async Task A_card_going_into_Review_starts_with_a_peer_review_and_asks_its_team()
        {
            int id = await CardInReviewAsync();

            TaskCard card = await CardAsync(id);
            Assert.Equal(TaskColumn.Review, card.Column);
            Assert.Equal(ReviewStage.Peer, card.ReviewStage);
            Assert.True(await WasAskedAsync(_ben, "peer review"));
            Assert.False(await WasAskedAsync(_cal, "peer review")); // another team
            Assert.False(await WasAskedAsync(_ana, "peer review")); // on the card
            Assert.False(await WasAskedAsync(_sue, "review"));      // supervisors come last
        }

        [Fact]
        public async Task One_peer_picks_up_the_review_and_their_approval_moves_it_to_team_review()
        {
            int id = await CardInReviewAsync();

            Assert.False((await _tasks.TakeReviewAsync(_test.Group.Id, id, As(_ana))).Success); // can't review your own card
            Assert.False((await _tasks.TakeReviewAsync(_test.Group.Id, id, As(_cal))).Success); // not in the same team
            Assert.True((await _tasks.TakeReviewAsync(_test.Group.Id, id, As(_ben))).Success);
            Assert.Equal(_ben.Id, (await CardAsync(id)).ReviewerId);

            Assert.True((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_ben))).Success);

            TaskCard card = await CardAsync(id);
            Assert.Equal(ReviewStage.Team, card.ReviewStage);
            Assert.Null(card.ReviewerId);
            Assert.Equal("Ben", card.PeerReviewedByName);
            Assert.True(await WasAskedAsync(_cal, "team review"));
            Assert.False(await WasAskedAsync(_ben, "team review")); // same team as Ana
        }

        [Fact]
        public async Task Once_someone_has_picked_up_a_review_nobody_else_can_do_it_until_they_let_it_go()
        {
            int id = await CardInReviewAsync(withTeams: false);

            await _tasks.TakeReviewAsync(_test.Group.Id, id, As(_ben));
            Result other = await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_dee));
            Assert.False(other.Success);
            Assert.Contains("Ben", other.Error);

            Assert.False((await _tasks.DropReviewAsync(_test.Group.Id, id, As(_dee))).Success);
            Assert.True((await _tasks.DropReviewAsync(_test.Group.Id, id, As(_ben))).Success);
            Assert.True((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_dee))).Success);
        }

        [Fact]
        public async Task The_team_review_is_done_by_another_team_and_then_a_supervisor_finishes_it()
        {
            int id = await CardInReviewAsync();
            await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_ben));

            Assert.False((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_ben))).Success); // same team as Ana
            Assert.True((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_cal))).Success);

            TaskCard card = await CardAsync(id);
            Assert.Equal(ReviewStage.Supervisor, card.ReviewStage);
            Assert.Equal("Cal", card.TeamReviewedByName);
            Assert.True(await WasAskedAsync(_sue, "supervisor review"));
            Assert.False((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_dee))).Success); // not a supervisor

            Assert.True((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_sue))).Success);
            card = await CardAsync(id);
            Assert.Equal(TaskColumn.Done, card.Column);
            Assert.Null(card.ReviewStage);
        }

        [Fact]
        public async Task When_nobody_on_the_card_has_a_team_anyone_else_can_review_but_not_twice()
        {
            int id = await CardInReviewAsync(withTeams: false);

            Assert.True((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_cal))).Success);
            Assert.False((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_cal))).Success); // did the peer review
            Assert.True((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_dee))).Success);
            Assert.Equal(ReviewStage.Supervisor, (await CardAsync(id)).ReviewStage);
        }

        [Fact]
        public async Task Only_a_supervisor_can_take_a_card_out_of_Review_and_it_starts_every_step_again()
        {
            int id = await CardInReviewAsync();
            await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_ben));

            Assert.False((await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.InProgress, 0, As(_ana))).Success);
            Assert.False((await _tasks.SendBackAsync(_test.Group.Id, id, "Fix the title", As(_cal))).Success);
            Assert.True((await _tasks.SendBackAsync(_test.Group.Id, id, "Add the closing steps", As(_sue))).Success);

            TaskCard card = await CardAsync(id);
            Assert.Equal(TaskColumn.InProgress, card.Column);
            Assert.Null(card.ReviewStage);
            Assert.Null(card.PeerReviewedByName);

            await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.Review, 0, As(_ana));
            Assert.Equal(ReviewStage.Peer, (await CardAsync(id)).ReviewStage);
        }

        [Fact]
        public async Task A_supervisor_can_ask_for_changes_and_keep_the_card_in_its_review_step()
        {
            int id = await CardInReviewAsync();
            await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_ben));
            await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_cal));
            await _tasks.TakeReviewAsync(_test.Group.Id, id, As(_sue));

            Assert.True((await _tasks.SendBackAsync(_test.Group.Id, id, "Just fix the typo on page 2", As(_sue), keepInReview: true)).Success);

            TaskCard card = await CardAsync(id);
            Assert.Equal(TaskColumn.Review, card.Column);
            Assert.Equal(ReviewStage.Supervisor, card.ReviewStage);
            Assert.Equal(_sue.Id, card.ReviewerId);
            Assert.Equal("Ben", card.PeerReviewedByName);
            Assert.Contains(await _notifications.GetAsync(_ana.Id),
                n => n.Kind == NotificationKind.SentBack && n.Detail == "Just fix the typo on page 2");
            Assert.Contains(await _test.Db.TaskComments.Where(c => c.TaskCardId == id).ToListAsync(), c => c.IsSendBack);
        }

        [Fact]
        public async Task Supervisors_only_see_work_in_their_list_once_it_reaches_supervisor_review()
        {
            int id = await CardInReviewAsync();
            Func<Task<List<int>>> queue = async () =>
                (await _tasks.GetReviewQueueAsync(_test.Group.Id)).Where(r => r.Kind == ReviewKind.Work).Select(r => r.Card.Id).ToList();

            Assert.Empty(await queue());
            await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_ben));
            Assert.Empty(await queue());
            await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_cal));
            Assert.Equal(new[] { id }, await queue());
        }

        // ---------- a supervisor can override ----------

        [Fact]
        public async Task A_supervisor_can_mark_a_card_done_straight_from_the_Backlog_without_a_story()
        {
            await CardInReviewAsync();
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id,
                new TaskInput("Just an idea", StoryStyle.FreeText, "", null, null, null, null, null, [_ana.Id]), bySupervisor: true);

            Assert.False((await _tasks.ApproveWorkAsync(_test.Group.Id, id, As(_ana))).Success); // not a supervisor
            Assert.True((await _tasks.ApproveWorkAsync(_test.Group.Id, id, As(_sue))).Success);

            TaskCard card = await CardAsync(id);
            Assert.Equal(TaskColumn.Done, card.Column);
            Assert.Equal("Sue", card.CompletedByName);
            Assert.Contains(await _test.Db.TaskEvents.Where(e => e.TaskCardId == id).Select(e => e.Text).ToListAsync(),
                t => t.Contains("straight from Backlog"));
            Assert.False((await _tasks.ApproveWorkAsync(_test.Group.Id, id, As(_sue))).Success); // already finished
        }

        [Fact]
        public async Task A_supervisor_can_finish_a_card_in_peer_review_even_while_someone_is_reviewing_it()
        {
            int id = await CardInReviewAsync();
            await _tasks.TakeReviewAsync(_test.Group.Id, id, As(_ben));

            Assert.True((await _tasks.ApproveWorkAsync(_test.Group.Id, id, As(_sue))).Success);

            TaskCard card = await CardAsync(id);
            Assert.Equal(TaskColumn.Done, card.Column);
            Assert.Null(card.ReviewStage);
            Assert.Null(card.ReviewerId);
        }

        [Fact]
        public async Task A_supervisor_can_approve_the_peer_and_team_steps_themselves()
        {
            int id = await CardInReviewAsync();
            await _tasks.TakeReviewAsync(_test.Group.Id, id, As(_ben));

            Assert.True((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_sue))).Success);
            Assert.True((await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_sue))).Success);

            TaskCard card = await CardAsync(id);
            Assert.Equal(ReviewStage.Supervisor, card.ReviewStage);
            Assert.Equal("Sue", card.PeerReviewedByName);
            Assert.Equal("Sue", card.TeamReviewedByName);
        }

        [Fact]
        public async Task A_supervisor_can_put_a_card_on_any_review_step_forward_or_back()
        {
            int id = await CardInReviewAsync();
            await _tasks.ApproveReviewAsync(_test.Group.Id, id, As(_ben));
            await _tasks.TakeReviewAsync(_test.Group.Id, id, As(_cal));

            Assert.False((await _tasks.SetReviewStageAsync(_test.Group.Id, id, ReviewStage.Supervisor, As(_ana))).Success);

            // Forward, skipping the team review Cal had picked up
            Assert.True((await _tasks.SetReviewStageAsync(_test.Group.Id, id, ReviewStage.Supervisor, As(_sue))).Success);
            TaskCard card = await CardAsync(id);
            Assert.Equal(ReviewStage.Supervisor, card.ReviewStage);
            Assert.Null(card.ReviewerId);
            Assert.Equal("Ben", card.PeerReviewedByName);
            Assert.True(await WasAskedAsync(_sue, "supervisor review"));

            // Back to the start: the peer review is to do again
            Assert.True((await _tasks.SetReviewStageAsync(_test.Group.Id, id, ReviewStage.Peer, As(_sue))).Success);
            card = await CardAsync(id);
            Assert.Equal(ReviewStage.Peer, card.ReviewStage);
            Assert.Null(card.PeerReviewedByName);
        }

        [Fact]
        public async Task A_supervisor_putting_a_card_on_a_review_step_moves_it_into_Review_and_approves_it()
        {
            await CardInReviewAsync();
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id,
                new TaskInput("Quick fix", StoryStyle.FreeText, "", null, null, null, null, null, [_ana.Id]), bySupervisor: true);

            Assert.True((await _tasks.SetReviewStageAsync(_test.Group.Id, id, ReviewStage.Team, As(_sue))).Success);

            TaskCard card = await CardAsync(id);
            Assert.Equal(TaskColumn.Review, card.Column);
            Assert.Equal(ReviewStage.Team, card.ReviewStage);
            Assert.True(card.IsApproved);
            Assert.True(await WasAskedAsync(_cal, "team review"));
        }

        [Fact]
        public async Task A_supervisor_can_move_a_card_out_of_the_Backlog_before_its_story_is_written()
        {
            await CardInReviewAsync();
            var (_, id) = await _tasks.CreateAsync(_test.Group.Id,
                new TaskInput("No story yet", StoryStyle.FreeText, "", null, null, null, null, null, []), bySupervisor: true);

            Assert.False((await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.InProgress, 0, As(_ana))).Success);
            Assert.True((await _tasks.MoveAsync(_test.Group.Id, id, TaskColumn.InProgress, 0, As(_sue))).Success);
            Assert.True((await CardAsync(id)).IsApproved);
        }
    }
}
