using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Schedule.Core.Entities.Enums;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Services
{
    /// <summary>What's typed into the card pop-up.</summary>
    public record TaskInput(
        string Title,
        StoryStyle Style,
        string Story,
        string Who,
        string What,
        string Why,
        TaskPriority? Priority,
        DateOnly? DueDate,
        IReadOnlyCollection<int> PeopleIds,
        int? Weight = null,
        int? ProjectId = null);

    /// <summary>A project, with how many cards it has and how many of those are completed.</summary>
    public record ProjectSummary(TaskProject Project, int Cards, int Done);

    /// <summary>What a supervisor is asked to do with a card on their Home page.</summary>
    public enum ReviewKind
    {
        /// <summary>Finished work in Review: approve it or send it back.</summary>
        Work,

        /// <summary>A new card's story, to approve before it can go into the sprint.</summary>
        Story,

        /// <summary>A card a supervisor wrote without a story, waiting for someone to write one (nothing to do yet).</summary>
        NeedsStory
    }

    /// <summary>A card waiting on a supervisor, how long it has waited, and how many documents it has to look at.</summary>
    public record ReviewItem(TaskCard Card, ReviewKind Kind, DateTimeOffset WaitingSince, int Documents);

    /// <summary>A picture or file being added: its name (which says what kind of file it is) and what's in it.</summary>
    public record NewFile(string Name, byte[] Data);

    /// <summary>Who is doing something on the board, and when (supervisors can approve; anyone can do the rest).</summary>
    public record TaskActor(string UserId, string Name, bool IsSupervisor, DateTimeOffset Now);

    /// <summary>
    /// The group's Tasks board: Backlog, This sprint, Work in progress and Review. Anyone can add cards and move them,
    /// with two rules: a supervisor approves a card's story before it leaves the Backlog, and only a supervisor can
    /// approve finished work out of Review (it then goes to the archive) or send it back to Work in progress.
    /// </summary>
    public class TaskService
    {
        public const int MaxTitle = 200;
        public const int MaxStory = 4000;
        public const int MaxPart = 1000;
        public const int MaxNote = 1000;
        public const int MaxChecklistItem = 300;
        public const int MaxComment = 2000;
        public const int MaxAttachmentName = 200;
        public const int MaxUrl = 2000;

        /// <summary>The biggest file that can be added (pictures are shrunk in the browser first, so they're much smaller).</summary>
        public const int MaxFileBytes = 5_000_000;
        public const int MaxFilesPerCard = 40;
        public const int MaxFilesPerComment = 5;
        public const int MaxLinksPerCard = 20;
        public const int MaxWeight = 5;

        /// <summary>The columns on the board (Done cards are in the archive instead).</summary>
        public static readonly IReadOnlyList<TaskColumn> BoardColumns =
            [TaskColumn.Backlog, TaskColumn.ThisSprint, TaskColumn.InProgress, TaskColumn.Review];

        private readonly IApplicationDbContextFactory _dbFactory;

        public TaskService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        // ---------- reading ----------

        /// <summary>Every card on the board (not the archive), with its people, in column order.</summary>
        public async Task<List<TaskCard>> GetBoardAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<TaskCard> cards = await db.TaskCards.AsNoTracking()
                .Include(t => t.People).ThenInclude(p => p.Employee)
                .Include(t => t.Supervisor)
                .Include(t => t.Checklist)
                .Include(t => t.Reviewer)
                .Include(t => t.Comments)
                .Where(t => t.GroupId == groupId && t.Column != TaskColumn.Done)
                .OrderBy(t => t.Column).ThenBy(t => t.Position)
                .ToListAsync();

            // Just the names of pictures and links (for the count on each card), not the pictures themselves
            ILookup<int, TaskAttachment> files = (await AttachmentList(db, db.TaskAttachments
                    .Where(a => a.TaskCard.GroupId == groupId && a.TaskCard.Column != TaskColumn.Done)).ToListAsync())
                .ToLookup(a => a.TaskCardId);
            foreach (TaskCard card in cards)
            {
                card.Attachments = files[card.Id].ToList();
            }
            return cards;
        }

        /// <summary>Finished cards, most recently finished first. <paramref name="search"/> matches the title or story.</summary>
        public async Task<List<TaskCard>> GetArchiveAsync(int groupId, string search = null)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<TaskCard> done = await db.TaskCards.AsNoTracking()
                .Include(t => t.People).ThenInclude(p => p.Employee)
                .Include(t => t.Supervisor)
                .Include(t => t.Project)
                .Where(t => t.GroupId == groupId && t.Column == TaskColumn.Done)
                .ToListAsync();

            search = search?.Trim();
            if (!string.IsNullOrEmpty(search))
            {
                done = done.Where(t => new[] { t.Title, t.Story, t.Who, t.What, t.Why }
                        .Any(s => s != null && s.Contains(search, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }
            return done.OrderByDescending(t => t.CompletedOn).ToList();
        }

        /// <summary>One card with everything on it: people, checklist, comments and history.</summary>
        /// <summary>Which group a card is in (null if there's no such card), so a link to it can open the right group.</summary>
        public async Task<int?> GetGroupIdAsync(int cardId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.TaskCards.Where(t => t.Id == cardId).Select(t => (int?)t.GroupId).FirstOrDefaultAsync();
        }

        public async Task<TaskCard> GetAsync(int groupId, int cardId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.AsNoTracking()
                .Include(t => t.People).ThenInclude(p => p.Employee)
                .Include(t => t.Supervisor)
                .Include(t => t.Checklist)
                .Include(t => t.Comments)
                .Include(t => t.History)
                .Include(t => t.Project)
                .Include(t => t.Reviewer)
                .FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card != null)
            {
                card.Checklist = card.Checklist.OrderBy(i => i.Position).ToList();
                card.Comments = card.Comments.OrderBy(c => c.Id).ToList();
                card.History = card.History.OrderBy(e => e.Id).ToList();
                card.Attachments = await AttachmentList(db, db.TaskAttachments.Where(a => a.TaskCardId == cardId)).ToListAsync();
                // Files added with a comment show on that comment
                foreach (TaskComment comment in card.Comments)
                {
                    comment.Attachments = card.Attachments.Where(a => a.TaskCommentId == comment.Id).ToList();
                }
            }
            return card;
        }

        /// <summary>
        /// The cards someone is on that are still on the board (for Home and the day report), furthest along first:
        /// Review, Work in progress, This sprint, then Backlog.
        /// </summary>
        public async Task<List<TaskCard>> GetCardsForPersonAsync(int groupId, int employeeId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<TaskCard> cards = await db.TaskCards.AsNoTracking()
                .Include(t => t.People).ThenInclude(p => p.Employee)
                .Include(t => t.Supervisor)
                .Include(t => t.Checklist)
                .Where(t => t.GroupId == groupId && t.Column != TaskColumn.Done && t.People.Any(p => p.EmployeeId == employeeId))
                .ToListAsync();
            return cards.OrderByDescending(t => t.Column).ThenBy(t => t.Position).ToList();
        }

        /// <summary>The column's name as people say it ("Work in progress").</summary>
        public static string ColumnName(TaskColumn c) => c switch
        {
            TaskColumn.Backlog => "Backlog",
            TaskColumn.ThisSprint => "This sprint",
            TaskColumn.InProgress => "Work in progress",
            TaskColumn.Review => "Review",
            _ => "Finished"
        };

        // ---------- writing ----------

        /// <summary>
        /// A new card, at the bottom of the Backlog. Its story needs a supervisor's approval before the sprint. A supervisor
        /// (<paramref name="bySupervisor"/>) can leave the story out for someone else to pick up and write.
        /// </summary>
        public async Task<(Result Result, int CardId)> CreateAsync(int groupId, TaskInput input, bool bySupervisor = false)
        {
            Result check = Check(input, storyOptional: bySupervisor);
            if (!check.Success)
            {
                return (check, 0);
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            HashSet<int> people = await InGroupAsync(db, groupId, input.PeopleIds, workersOnly: true);
            int bottom = await db.TaskCards.Where(t => t.GroupId == groupId && t.Column == TaskColumn.Backlog)
                .Select(t => (int?)t.Position).MaxAsync() ?? -1;

            var card = new TaskCard { GroupId = groupId, Column = TaskColumn.Backlog, Position = bottom + 1 };
            Apply(card, input);
            card.ProjectId = await ProjectInGroupAsync(db, groupId, input.ProjectId);
            card.People = people.Select(id => new TaskCardPerson { EmployeeId = id }).ToList();
            card.History.Add(new TaskEvent { Text = "Wrote the card" });

            db.TaskCards.Add(card);
            await db.SaveChangesAsync();

            await Notify.PeopleAsync(db, groupId, people, NotificationKind.Assigned, $"put you on {Quote(card)}", CardLink(card.Id));
            if (HasStory(card))
            {
                await Notify.SupervisorsAsync(db, groupId, NotificationKind.NeedsApproval,
                    $"wrote {Quote(card)}, which needs its story approved", CardLink(card.Id));
            }
            await db.SaveChangesAsync();
            return (Result.Ok(), card.Id);
        }

        /// <summary>
        /// Changes a card. An approved story stays approved (the approval isn't lost by fixing a typo). Only supervisors
        /// (<paramref name="bySupervisor"/>) can save a card without a story.
        /// </summary>
        public async Task<Result> UpdateAsync(int groupId, int cardId, TaskInput input, bool bySupervisor = false)
        {
            Result check = Check(input, storyOptional: bySupervisor);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.People).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }

            // What changed, for the card's history
            string oldTitle = card.Title, oldStory = StoryText(card);
            TaskPriority? oldPriority = card.Priority;
            DateOnly? oldDue = card.DueDate;
            int? oldWeight = card.Weight;
            int? oldProject = card.ProjectId;
            bool hadStory = HasStory(card);
            HashSet<int> before = card.People.Select(p => p.EmployeeId).ToHashSet();

            Apply(card, input);
            card.ProjectId = await ProjectInGroupAsync(db, groupId, input.ProjectId);
            HashSet<int> wanted = await InGroupAsync(db, groupId, input.PeopleIds, workersOnly: true);
            card.People.RemoveAll(p => !wanted.Contains(p.EmployeeId));
            foreach (int id in wanted.Where(id => card.People.All(p => p.EmployeeId != id)))
            {
                card.People.Add(new TaskCardPerson { EmployeeId = id });
            }

            var changes = new List<string>();
            if (card.Title != oldTitle)
            {
                changes.Add("the title");
            }
            if (StoryText(card) != oldStory)
            {
                changes.Add("the story");
            }
            if (card.Priority != oldPriority)
            {
                changes.Add("the priority");
            }
            if (card.DueDate != oldDue)
            {
                changes.Add("the due date");
            }
            if (card.ProjectId != oldProject)
            {
                changes.Add("the project");
            }
            if (card.Weight != oldWeight)
            {
                changes.Add("the weight");
            }
            if (!before.SetEquals(wanted))
            {
                changes.Add("who's on it");
            }
            if (changes.Count > 0)
            {
                Log(db, card, "Changed " + JoinAnd(changes));
            }
            await Notify.PeopleAsync(db, groupId, wanted.Except(before), NotificationKind.Assigned, $"put you on {Quote(card)}", CardLink(card.Id));

            // A card a supervisor wrote without a story now has one: it's ready to approve
            if (!hadStory && HasStory(card) && !card.IsApproved)
            {
                await NotifyCardSupervisorsAsync(db, groupId, card, NotificationKind.NeedsApproval,
                    $"wrote the story for {Quote(card)}, so it's ready to approve");
            }

            await db.SaveChangesAsync();
            if (card.ProjectId != oldProject)
            {
                // Its folder in Docs moves to the new project's folder
                await DocService.CardProjectChangedAsync(db, card, oldProject);
            }
            return Result.Ok();
        }

        /// <summary>Tells the card's supervisor, or every supervisor if it doesn't have one yet.</summary>
        private static async Task NotifyCardSupervisorsAsync(IApplicationDbContext db, int groupId, TaskCard card,
            NotificationKind kind, string text, string detail = null)
        {
            if (card.SupervisorId is int supervisor)
            {
                await Notify.PeopleAsync(db, groupId, [supervisor], kind, text, CardLink(card.Id), detail);
            }
            else
            {
                await Notify.SupervisorsAsync(db, groupId, kind, text, CardLink(card.Id), detail);
            }
        }

        /// <summary>
        /// Drags a card to a column, at <paramref name="index"/> (0 = the top; past the end = the bottom).
        /// A card can't leave the Backlog until its story is approved, and it can't be dragged into the archive.
        /// When a supervisor (<paramref name="actor"/>) moves a card out of the Backlog, that approves its story.
        /// </summary>
        public async Task<Result> MoveAsync(int groupId, int cardId, TaskColumn to, int index, TaskActor actor = null)
        {
            if (to == TaskColumn.Done)
            {
                return Result.Fail("A supervisor approves finished work from Review, and it then goes to Completed.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.People).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (card.Column == TaskColumn.Done)
            {
                return Result.Fail("That card is finished. A supervisor can put it back on the board from Completed.");
            }
            bool approving = false;
            if (to != TaskColumn.Backlog && !card.IsApproved)
            {
                if (actor?.IsSupervisor != true)
                {
                    return Result.Fail("A supervisor needs to approve this card's story before it goes into the sprint.");
                }
                approving = true; // a supervisor moving it on is their approval (even without a story: they can override)
            }

            TaskColumn from = card.Column;
            if (from == TaskColumn.Review && to != TaskColumn.Review)
            {
                if (actor?.IsSupervisor != true)
                {
                    return Result.Fail("Only a supervisor can send a card back from Review. Reviewers give feedback in the comments, then approve their step.");
                }
                ClearReview(card); // a supervisor taking it out: it goes through every review step again next time
            }
            await PlaceAsync(db, card, to, index);
            if (approving)
            {
                await ApproveAsync(db, groupId, card, actor!, $"Approved the story by moving it from {ColumnName(from)} to {ColumnName(to)}");
            }
            else if (from != to)
            {
                Log(db, card, $"Moved it from {ColumnName(from)} to {ColumnName(to)}");
            }
            if (to == TaskColumn.Review && from != TaskColumn.Review)
            {
                // It starts with a peer review. Name any documents to look at, so reviewers know what's waiting
                List<string> documents = await db.TaskAttachments
                    .Where(a => a.TaskCardId == card.Id && a.ContentType == "text/html")
                    .OrderByDescending(a => a.Id).Select(a => a.Name).ToListAsync();
                ClearReview(card);
                card.ReviewStage = ReviewStage.Peer;
                await AskReviewersAsync(db, groupId, card,
                    documents.Count == 0 ? null : (documents.Count == 1 ? "Document: " : "Documents: ") + string.Join(", ", documents));
            }
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Adds someone to a card ("I'll take this").</summary>
        public async Task<Result> PickUpAsync(int groupId, int cardId, int employeeId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.People).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if ((await InGroupAsync(db, groupId, [employeeId])).Count == 0)
            {
                return Result.Fail("You're not in this group.");
            }
            if (await db.Employees.AnyAsync(e => e.Id == employeeId && e.IsBoss))
            {
                return Result.Fail("Supervisors aren't put on cards. Set yourself as the card's supervisor instead.");
            }
            if (card.People.All(p => p.EmployeeId != employeeId))
            {
                card.People.Add(new TaskCardPerson { EmployeeId = employeeId });
                Log(db, card, "Picked it up");
                await db.SaveChangesAsync();
            }
            return Result.Ok();
        }

        /// <summary>Takes someone off a card.</summary>
        public async Task<Result> LeaveAsync(int groupId, int cardId, int employeeId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.People).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (card.People.RemoveAll(p => p.EmployeeId == employeeId) > 0)
            {
                Log(db, card, "Came off the card");
            }
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>A supervisor approves the card's story, so it can go into the sprint.</summary>
        public async Task<Result> ApproveStoryAsync(int groupId, int cardId, TaskActor actor)
        {
            if (!actor.IsSupervisor)
            {
                return Result.Fail("Only a supervisor can approve a story.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            // A supervisor can approve it before its story is written: they can override

            // Approved from the Backlog: it's ready for the sprint, so it moves straight into This sprint
            if (card.Column == TaskColumn.Backlog)
            {
                await PlaceAsync(db, card, TaskColumn.ThisSprint, int.MaxValue);
                await ApproveAsync(db, groupId, card, actor, "Approved the story and moved it to This sprint");
            }
            else
            {
                await ApproveAsync(db, groupId, card, actor, "Approved the story");
            }
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// A supervisor changes their mind about a story they (or another supervisor) approved. Only while the work hasn't
        /// started: in This sprint it goes back to the Backlog, since only approved stories can be in the sprint.
        /// </summary>
        public async Task<Result> UnapproveStoryAsync(int groupId, int cardId, TaskActor actor)
        {
            if (!actor.IsSupervisor)
            {
                return Result.Fail("Only a supervisor can undo an approval.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (!card.IsApproved)
            {
                return Result.Ok(); // already not approved
            }
            if (card.Column is not (TaskColumn.Backlog or TaskColumn.ThisSprint))
            {
                return Result.Fail("Work on this card has already started, so its approval can't be undone. Move it back to the Backlog or This sprint first.");
            }

            card.IsApproved = false;
            card.ApprovedById = null;
            card.ApprovedByName = null;
            card.ApprovedOn = null;
            if (card.Column == TaskColumn.ThisSprint)
            {
                await PlaceAsync(db, card, TaskColumn.Backlog, 0);
                Log(db, card, "Undid the story's approval and moved it back to the Backlog");
            }
            else
            {
                Log(db, card, "Undid the story's approval");
            }
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// A supervisor sets themselves as the card's supervisor (<paramref name="supervisorId"/>), or stops being it (null).
        /// The card then shows on their Tasks page, and they're the one told when it's ready to approve or review. Every
        /// supervisor still sees it. Taking over from another supervisor is allowed.
        /// </summary>
        public async Task<Result> SetSupervisorAsync(int groupId, int cardId, int? supervisorId, TaskActor actor)
        {
            if (!actor.IsSupervisor)
            {
                return Result.Fail("Only supervisors can supervise cards.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.Supervisor).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }

            Employee supervisor = null;
            if (supervisorId is int id)
            {
                supervisor = await db.Employees.FirstOrDefaultAsync(e => e.Id == id && e.GroupId == groupId && e.IsActive && e.IsBoss);
                if (supervisor == null)
                {
                    return Result.Fail("Only a supervisor in this group can supervise a card.");
                }
            }
            if (card.SupervisorId == supervisorId)
            {
                return Result.Ok();
            }

            string before = card.Supervisor?.Name;
            card.SupervisorId = supervisor?.Id;
            Log(db, card, supervisor == null
                ? "Stopped supervising the card"
                : before == null ? "Became the card's supervisor" : $"Became the card's supervisor, taking over from {before}");
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Marks the story approved, writes it in the history and tells whoever wrote it and the people on it.</summary>
        private static async Task ApproveAsync(IApplicationDbContext db, int groupId, TaskCard card, TaskActor actor, string history)
        {
            card.IsApproved = true;
            card.ApprovedById = actor.UserId;
            card.ApprovedByName = actor.Name;
            card.ApprovedOn = actor.Now;
            Log(db, card, history);
            List<int> told = await PeopleOnAsync(db, card.Id);
            if (await Notify.EmployeeForUserAsync(db, groupId, card.CreatedById) is int writer)
            {
                told.Add(writer);
            }
            await Notify.PeopleAsync(db, groupId, told, NotificationKind.Approved, $"approved the story on {Quote(card)}", CardLink(card.Id));
        }

        /// <summary>
        /// A supervisor approves a card as finished: it leaves the board for the archive. Usually that's finished work in
        /// supervisor review, but a supervisor can override and mark any card on the board done, from any column, without
        /// a story and without the peer and team reviews.
        /// </summary>
        public async Task<Result> ApproveWorkAsync(int groupId, int cardId, TaskActor actor)
        {
            if (!actor.IsSupervisor)
            {
                return Result.Fail("Only a supervisor can approve finished work.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (card.Column == TaskColumn.Done)
            {
                return Result.Fail("That card is already finished.");
            }

            // The usual way: approved after the peer and team reviews. Anything else is a supervisor marking it done directly.
            bool usual = card.Column == TaskColumn.Review && card.ReviewStage is null or ReviewStage.Supervisor;
            string how = usual ? "Approved it as finished"
                : card.Column == TaskColumn.Review ? $"Marked it done, skipping the rest of its review (it was in {StageName(card.ReviewStage!.Value).ToLowerInvariant()})"
                : $"Marked it done straight from {ColumnName(card.Column)}";

            await CloseGapAsync(db, card);
            card.Column = TaskColumn.Done;
            card.Position = 0;
            card.CompletedOn = actor.Now;
            card.CompletedByName = actor.Name;
            card.SentBackNote = null;
            ClearReview(card);
            card.SentBackByName = null;
            card.SentBackOn = null;
            Log(db, card, how);
            await Notify.PeopleAsync(db, groupId, await PeopleOnAsync(db, card.Id), NotificationKind.Finished,
                $"approved {Quote(card)} as finished", CardLink(card.Id));
            await db.SaveChangesAsync();
            // Its files in Docs become approved
            await DocService.CardApprovedAsync(db, card);
            return Result.Ok();
        }

        /// <summary>
        /// A supervisor sends work in Review back to Work in progress, saying what still needs doing; it then goes through
        /// every review step again. With <paramref name="keepInReview"/> (a small fix, or working on it together) it stays
        /// in its review step instead, and the note just goes to the people on it.
        /// </summary>
        public async Task<Result> SendBackAsync(int groupId, int cardId, string note, TaskActor actor, bool keepInReview = false)
        {
            if (!actor.IsSupervisor)
            {
                return Result.Fail("Only a supervisor can send work back.");
            }
            note = note?.Trim() ?? "";
            if (note.Length == 0)
            {
                return Result.Fail("Say what still needs doing, so they know what to fix.");
            }
            if (note.Length > MaxNote)
            {
                return Result.Fail($"Keep the note under {MaxNote} characters.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (card.Column != TaskColumn.Review)
            {
                return Result.Fail("Only cards in Review can be sent back.");
            }

            if (keepInReview && card.ReviewStage != null)
            {
                // A small fix, or working on it together: it stays where it is in Review until the supervisor is ready
                string step = StageName(card.ReviewStage.Value).ToLowerInvariant();
                Log(db, card, $"Asked for changes, keeping it in {step}");
                await Notify.PeopleAsync(db, groupId, await PeopleOnAsync(db, card.Id), NotificationKind.SentBack,
                    $"asked for changes on {Quote(card)} (it stays in {step})", CardLink(card.Id), note);
            }
            else
            {
                // Back to Work in progress: next time it goes through every review step again
                await PlaceAsync(db, card, TaskColumn.InProgress, 0);
                ClearReview(card);
                card.SentBackNote = note;
                card.SentBackByName = actor.Name;
                card.SentBackOn = actor.Now;
                Log(db, card, "Sent it back to Work in progress");
                await Notify.PeopleAsync(db, groupId, await PeopleOnAsync(db, card.Id), NotificationKind.SentBack,
                    $"sent {Quote(card)} back to Work in progress", CardLink(card.Id), note);
            }
            // The note also goes in the comments, so the conversation about the card stays in one place
            db.TaskComments.Add(new TaskComment { TaskCard = card, Text = note, IsSendBack = true });
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>A supervisor puts a finished card back on the board (at the top of the Backlog).</summary>
        public async Task<Result> RestoreAsync(int groupId, int cardId, TaskActor actor)
        {
            if (!actor.IsSupervisor)
            {
                return Result.Fail("Only a supervisor can put a finished card back on the board.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (card.Column != TaskColumn.Done)
            {
                return Result.Fail("That card is already on the board.");
            }

            await PlaceAsync(db, card, TaskColumn.Backlog, 0);
            card.CompletedOn = null;
            card.CompletedByName = null;
            Log(db, card, "Put it back on the board");
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Deletes a card for good. Supervisors can delete any card; everyone else only cards they wrote.</summary>
        public async Task<Result> DeleteAsync(int groupId, int cardId, TaskActor actor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.People).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (!actor.IsSupervisor && card.CreatedById != actor.UserId)
            {
                return Result.Fail("You can only delete cards you wrote. Ask a supervisor about this one.");
            }

            await CloseGapAsync(db, card);
            await RemoveCardAsync(db, card);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Removes a card and everything on it (its people need to be loaded). Saved by the caller.</summary>
        private static async Task RemoveCardAsync(IApplicationDbContext db, TaskCard card)
        {
            // Its files in Docs go too, unless approved (those stay, no longer pointing at the card)
            await DocService.CardRemovedAsync(db, card);
            db.TaskCardPeople.RemoveRange(card.People);
            db.DayReportCards.RemoveRange(await db.DayReportCards.Where(c => c.TaskCardId == card.Id).ToListAsync());
            db.TaskChecklistItems.RemoveRange(await db.TaskChecklistItems.Where(i => i.TaskCardId == card.Id).ToListAsync());
            db.TaskComments.RemoveRange(await db.TaskComments.Where(c => c.TaskCardId == card.Id).ToListAsync());
            db.TaskEvents.RemoveRange(await db.TaskEvents.Where(e => e.TaskCardId == card.Id).ToListAsync());
            // Files without their data (so it isn't loaded just to delete it), but with what they belong to, so they're
            // deleted before the comments they were added with
            db.TaskAttachments.RemoveRange(await FileStubsAsync(db, db.TaskAttachments.Where(a => a.TaskCardId == card.Id)));
            db.TaskCards.Remove(card);
        }

        // ---------- checklist ----------

        /// <summary>Adds a step to the bottom of a card's checklist.</summary>
        public async Task<Result> AddChecklistItemAsync(int groupId, int cardId, string text)
        {
            text = text?.Trim() ?? "";
            if (text.Length == 0)
            {
                return Result.Fail("Type the step to add.");
            }
            if (text.Length > MaxChecklistItem)
            {
                return Result.Fail($"Keep it under {MaxChecklistItem} characters.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (card.Column == TaskColumn.Done)
            {
                return Finished;
            }

            int bottom = await db.TaskChecklistItems.Where(i => i.TaskCardId == cardId)
                .Select(i => (int?)i.Position).MaxAsync() ?? -1;
            db.TaskChecklistItems.Add(new TaskChecklistItem { TaskCardId = cardId, Text = text, Position = bottom + 1 });
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Ticks a step off (or un-ticks it), remembering who ticked it.</summary>
        public async Task<Result> SetChecklistItemDoneAsync(int groupId, int itemId, bool done, TaskActor actor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskChecklistItem item = await db.TaskChecklistItems.Include(i => i.TaskCard)
                .FirstOrDefaultAsync(i => i.Id == itemId && i.TaskCard.GroupId == groupId);
            if (item == null)
            {
                return Result.Fail("That step could not be found. It may have been deleted.");
            }
            if (item.TaskCard.Column == TaskColumn.Done)
            {
                return Finished;
            }
            if (item.IsDone == done)
            {
                return Result.Ok();
            }

            item.IsDone = done;
            item.DoneByName = done ? actor.Name : null;
            item.DoneOn = done ? actor.Now : null;
            Log(db, item.TaskCard, done ? $"Ticked off “{item.Text}”" : $"Un-ticked “{item.Text}”");
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        public async Task<Result> DeleteChecklistItemAsync(int groupId, int itemId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskChecklistItem item = await db.TaskChecklistItems.Include(i => i.TaskCard)
                .FirstOrDefaultAsync(i => i.Id == itemId && i.TaskCard.GroupId == groupId);
            if (item == null)
            {
                return Result.Ok(); // already gone
            }
            if (item.TaskCard.Column == TaskColumn.Done)
            {
                return Finished;
            }

            db.TaskChecklistItems.Remove(item);
            List<TaskChecklistItem> rest = await db.TaskChecklistItems
                .Where(i => i.TaskCardId == item.TaskCardId && i.Id != item.Id)
                .OrderBy(i => i.Position).ToListAsync();
            for (int i = 0; i < rest.Count; i++)
            {
                rest[i].Position = i;
            }
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        // ---------- HTML documents and the pictures they use ----------

        /// <summary>
        /// An HTML document's own content, for the viewer's private link (which has already checked who may see it).
        /// Null if it isn't an HTML document.
        /// </summary>
        public async Task<(byte[] Data, string Name)?> GetDocumentAsync(int attachmentId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            var doc = await db.TaskAttachments.AsNoTracking()
                .Where(a => a.Id == attachmentId && a.Data != null && a.ContentType == "text/html")
                .Select(a => new { a.Data, a.Name })
                .FirstOrDefaultAsync();
            return doc == null ? null : (doc.Data, doc.Name);
        }

        /// <summary>
        /// An HTML document ready for the viewer: pictures it points at next to itself (like
        /// "documentation-assets/step-1.png") are put straight into the page from the files on its card, so it shows them
        /// without fetching anything else. Pictures that aren't on the card are left as they are. Null if it isn't an HTML
        /// document.
        /// </summary>
        public async Task<(byte[] Data, string Name)?> GetDocumentWithPicturesAsync(int attachmentId)
        {
            var doc = await GetDocumentAsync(attachmentId);
            if (doc == null)
            {
                return null;
            }

            return (await DocumentPictures.InlineAsync(doc.Value.Data, path => GetDocumentFileAsync(attachmentId, path)), doc.Value.Name);
        }

        /// <summary>
        /// A file a document points at, like "documentation-assets/step-1.png", found among the files on the same card
        /// by its name (folders are ignored, and so is the end of the name if it was changed, e.g. a big .png saved as .jpg).
        /// Other HTML documents aren't returned.
        /// </summary>
        public async Task<(byte[] Data, string ContentType)?> GetDocumentFileAsync(int documentId, string path)
        {
            string wanted = FileNameOf(path);
            if (wanted.Length == 0)
            {
                return null;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            int? cardId = await db.TaskAttachments.Where(a => a.Id == documentId && a.ContentType == "text/html")
                .Select(a => (int?)a.TaskCardId).FirstOrDefaultAsync();
            if (cardId == null)
            {
                return null;
            }

            var files = await db.TaskAttachments.AsNoTracking()
                .Where(a => a.TaskCardId == cardId && a.Data != null && a.ContentType != "text/html")
                .Select(a => new { a.Id, a.Name })
                .ToListAsync();
            var match = files.Where(f => string.Equals(f.Name, wanted, StringComparison.OrdinalIgnoreCase)).MaxBy(f => f.Id)
                        ?? files.Where(f => SameBaseName(f.Name, wanted)).MaxBy(f => f.Id);
            if (match == null)
            {
                return null;
            }

            var file = await db.TaskAttachments.AsNoTracking().Where(a => a.Id == match.Id)
                .Select(a => new { a.Data, a.ContentType }).FirstAsync();
            return (file.Data, file.ContentType);
        }

        // src="..." and href="..." that point at a file next to the document (not a web address, data or #anchor)
        private static readonly System.Text.RegularExpressions.Regex LocalReference = new(
            @"\b(?:src|href)\s*=\s*[""']([^""'#?]+\.(?:png|jpe?g|gif|webp|pdf))[""']",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// The files a document points at that aren't on its card yet (by file name), so people know what to add.
        /// </summary>
        public async Task<List<string>> GetMissingDocumentFilesAsync(int groupId, int documentId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            var doc = await db.TaskAttachments.AsNoTracking()
                .Where(a => a.Id == documentId && a.ContentType == "text/html" && a.TaskCard.GroupId == groupId)
                .Select(a => new { a.Data, a.TaskCardId })
                .FirstOrDefaultAsync();
            if (doc == null)
            {
                return [];
            }

            string html = System.Text.Encoding.UTF8.GetString(doc.Data);
            List<string> wanted = LocalReference.Matches(html)
                .Select(m => m.Groups[1].Value.Trim())
                .Where(p => !p.Contains("://") && !p.StartsWith("//") && !p.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                .Select(FileNameOf)
                .Where(n => n.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (wanted.Count == 0)
            {
                return [];
            }

            List<string> have = await db.TaskAttachments
                .Where(a => a.TaskCardId == doc.TaskCardId && a.Data != null)
                .Select(a => a.Name)
                .ToListAsync();
            return wanted
                .Where(w => !have.Any(h => string.Equals(h, w, StringComparison.OrdinalIgnoreCase) || SameBaseName(h, w)))
                .ToList();
        }

        /// <summary>"documentation-assets/step%201.png" → "step 1.png".</summary>
        private static string FileNameOf(string path)
        {
            string decoded = Uri.UnescapeDataString(path ?? "").Replace('\\', '/');
            return decoded.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim() ?? "";
        }

        private static bool SameBaseName(string a, string b) =>
            string.Equals(System.IO.Path.GetFileNameWithoutExtension(a), System.IO.Path.GetFileNameWithoutExtension(b),
                StringComparison.OrdinalIgnoreCase);

        // ---------- projects (related cards, folded into one stack in each column) ----------

        public const int MaxProjectName = 60;

        /// <summary>The colours a project can have (the first is the default).</summary>
        public static readonly IReadOnlyList<string> ProjectColors =
            ["#7c3aed", "#006eb6", "#0d9488", "#16a34a", "#d97706", "#ea580c", "#dc2626", "#db2777"];

        /// <summary>The group's projects, by name, with how many cards each has and how many of those are completed.</summary>
        public async Task<List<ProjectSummary>> GetProjectsAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<TaskProject> projects = await db.TaskProjects.AsNoTracking()
                .Where(p => p.GroupId == groupId)
                .OrderBy(p => p.Name)
                .ToListAsync();
            var counts = await db.TaskCards
                .Where(t => t.GroupId == groupId && t.ProjectId != null)
                .GroupBy(t => t.ProjectId)
                .Select(g => new { Id = g.Key!.Value, Cards = g.Count(), Done = g.Count(t => t.Column == TaskColumn.Done) })
                .ToListAsync();
            return projects
                .Select(p => counts.FirstOrDefault(c => c.Id == p.Id) is { } c
                    ? new ProjectSummary(p, c.Cards, c.Done)
                    : new ProjectSummary(p, 0, 0))
                .ToList();
        }

        /// <summary>Makes a project (anyone can). Returns its number, to put a card in it straight away.</summary>
        public async Task<(Result Result, int ProjectId)> CreateProjectAsync(int groupId, string name, string color)
        {
            Result check = CheckProject(ref name);
            if (!check.Success)
            {
                return (check, 0);
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            if (await db.TaskProjects.AnyAsync(p => p.GroupId == groupId && p.Name == name))
            {
                return (Result.Fail("There's already a project with that name."), 0);
            }
            var project = new TaskProject { GroupId = groupId, Name = name, Color = ColorOrDefault(color) };
            db.TaskProjects.Add(project);
            await db.SaveChangesAsync();
            return (Result.Ok(), project.Id);
        }

        /// <summary>Renames a project or changes its colour: whoever made it, or a supervisor.</summary>
        public async Task<Result> UpdateProjectAsync(int groupId, int projectId, string name, string color, TaskActor actor)
        {
            Result check = CheckProject(ref name);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskProject project = await db.TaskProjects.FirstOrDefaultAsync(p => p.Id == projectId && p.GroupId == groupId);
            if (project == null)
            {
                return Result.Fail("That project could not be found. It may have been deleted.");
            }
            if (!actor.IsSupervisor && project.CreatedById != actor.UserId)
            {
                return Result.Fail("Only whoever made the project, or a supervisor, can change it.");
            }
            if (await db.TaskProjects.AnyAsync(p => p.GroupId == groupId && p.Id != projectId && p.Name == name))
            {
                return Result.Fail("There's already a project with that name.");
            }

            project.Name = name;
            project.Color = ColorOrDefault(color);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// Deletes a project (whoever made it, or a supervisor). With <paramref name="deleteCards"/> its cards are deleted
        /// too, completed ones included; otherwise they stay on the board, just without a project. Deleting cards other
        /// people wrote takes a supervisor, the same as deleting a card on its own.
        /// </summary>
        public async Task<Result> DeleteProjectAsync(int groupId, int projectId, TaskActor actor, bool deleteCards = false)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskProject project = await db.TaskProjects.FirstOrDefaultAsync(p => p.Id == projectId && p.GroupId == groupId);
            if (project == null)
            {
                return Result.Ok(); // already gone
            }
            if (!actor.IsSupervisor && project.CreatedById != actor.UserId)
            {
                return Result.Fail("Only whoever made the project, or a supervisor, can delete it.");
            }

            List<TaskCard> cards = await db.TaskCards.Include(t => t.People).Where(t => t.ProjectId == projectId).ToListAsync();
            if (deleteCards)
            {
                if (!actor.IsSupervisor && cards.Any(c => c.CreatedById != actor.UserId))
                {
                    return Result.Fail("Some of its cards were written by other people, so only a supervisor can delete them. " +
                                       "You can keep the cards and delete just the project.");
                }
                foreach (TaskCard card in cards)
                {
                    await RemoveCardAsync(db, card);
                }
            }
            else
            {
                foreach (TaskCard card in cards)
                {
                    card.ProjectId = null;
                    Log(db, card, $"Came out of the project “{project.Name}” (it was deleted)");
                }
            }
            // Its folder in Docs stays, as an ordinary folder with the project's name
            await DocService.ProjectRemovedAsync(db, project);
            db.TaskProjects.Remove(project);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        private static Result CheckProject(ref string name)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0)
            {
                return Result.Fail("Give the project a name.");
            }
            if (name.Length > MaxProjectName)
            {
                return Result.Fail($"Keep the project name under {MaxProjectName} characters.");
            }
            return Result.Ok();
        }

        private static string ColorOrDefault(string color) =>
            color != null && System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$") ? color.ToLowerInvariant() : ProjectColors[0];

        /// <summary>The project a card should be in: the one asked for if it's in the group, otherwise none.</summary>
        private static async Task<int?> ProjectInGroupAsync(IApplicationDbContext db, int groupId, int? projectId) =>
            projectId is int id && await db.TaskProjects.AnyAsync(p => p.Id == id && p.GroupId == groupId) ? id : null;

        // ---------- the review steps: peer, then team, then supervisor ----------

        /// <summary>The name of a review step, e.g. "Peer review".</summary>
        public static string StageName(ReviewStage stage) => stage switch
        {
            ReviewStage.Peer => "Peer review",
            ReviewStage.Team => "Team review",
            _ => "Supervisor review"
        };

        /// <summary>
        /// Who can do a card's review step, from the group's <paramref name="people"/> (with their teams). Nobody reviews a
        /// card they're on. Peer review: someone in the same team as the people on the card. Team review: someone from a
        /// different team (not whoever did the peer review). Supervisor review: a supervisor. When the people on the card
        /// aren't in a team yet, or nobody fits, anyone not on the card can do the peer and team reviews, so a card never
        /// gets stuck. The card's people need to be loaded.
        /// </summary>
        public static List<Employee> ReviewersFor(TaskCard card, ReviewStage stage, IEnumerable<Employee> people)
        {
            List<Employee> everyone = people.Where(e => e.IsActive).ToList();
            HashSet<int> onCard = card.People.Select(p => p.EmployeeId).ToHashSet();
            HashSet<int> cardTeams = everyone
                .Where(e => onCard.Contains(e.Id) && e.TeamId != null)
                .Select(e => e.TeamId!.Value)
                .ToHashSet();
            List<Employee> notOnCard = everyone.Where(e => !onCard.Contains(e.Id)).ToList();

            switch (stage)
            {
                case ReviewStage.Peer:
                    List<Employee> peers = cardTeams.Count == 0
                        ? notOnCard
                        : notOnCard.Where(e => e.TeamId is int t && cardTeams.Contains(t)).ToList();
                    return peers.Count > 0 ? peers : notOnCard;

                case ReviewStage.Team:
                    List<Employee> others = notOnCard.Where(e => e.Id != card.PeerReviewerId).ToList();
                    List<Employee> otherTeams = cardTeams.Count == 0
                        ? others
                        : others.Where(e => e.TeamId is int t && !cardTeams.Contains(t)).ToList();
                    return otherTeams.Count > 0 ? otherTeams : others.Count > 0 ? others : notOnCard;

                default:
                    return everyone.Where(e => e.IsBoss).ToList();
            }
        }

        /// <summary>Why someone can't do a review step.</summary>
        private static string NotYourReview(TaskCard card, ReviewStage stage, int me) =>
            card.People.Any(p => p.EmployeeId == me)
                ? "You're working on this card, so someone else reviews it."
                : stage switch
                {
                    ReviewStage.Peer => "The peer review is done by someone in the same team as the people on the card.",
                    ReviewStage.Team => "The team review is done by someone from a different team than the people on the card.",
                    _ => "Only a supervisor can do the supervisor review."
                };

        private static Task<List<Employee>> ActivePeopleAsync(IApplicationDbContext db, int groupId) =>
            db.Employees.AsNoTracking().Where(e => e.GroupId == groupId && e.IsActive).ToListAsync();

        private static void ClearReview(TaskCard card)
        {
            card.ReviewStage = null;
            card.ReviewerId = null;
            card.PeerReviewerId = null;
            card.PeerReviewedByName = null;
            card.TeamReviewerId = null;
            card.TeamReviewedByName = null;
        }

        /// <summary>Tells everyone who can do the card's current review step that it's waiting for them.</summary>
        private static async Task AskReviewersAsync(IApplicationDbContext db, int groupId, TaskCard card, string detail = null)
        {
            ReviewStage stage = card.ReviewStage!.Value;
            string text = $"sent {Quote(card)} for {StageName(stage).ToLowerInvariant()}";
            if (stage == ReviewStage.Supervisor)
            {
                await NotifyCardSupervisorsAsync(db, groupId, card, NotificationKind.ReadyForReview, text, detail);
                return;
            }
            List<int> reviewers = ReviewersFor(card, stage, await ActivePeopleAsync(db, groupId)).Select(e => e.Id).ToList();
            await Notify.PeopleAsync(db, groupId, reviewers, NotificationKind.ReadyForReview, text, CardLink(card.Id), detail);
        }

        /// <summary>The card's review step, after checking it's in Review and waiting for one.</summary>
        private static Result InReview(TaskCard card) =>
            card == null ? NotFound
            : card.Column != TaskColumn.Review || card.ReviewStage == null ? Result.Fail("This card isn't waiting for a review.")
            : Result.Ok();

        private static async Task<Result> SomeoneElseReviewingAsync(IApplicationDbContext db, TaskCard card, int me)
        {
            if (card.ReviewerId is not int reviewer || reviewer == me)
            {
                return Result.Ok();
            }
            string name = await db.Employees.Where(e => e.Id == reviewer).Select(e => e.Name).FirstOrDefaultAsync() ?? "Someone";
            return Result.Fail($"{name} is already doing the {StageName(card.ReviewStage!.Value).ToLowerInvariant()} of this card.");
        }

        /// <summary>
        /// Someone who can do the card's current review step picks it up ("I'll review this"), so others know it's taken.
        /// Only one person does each step.
        /// </summary>
        public async Task<Result> TakeReviewAsync(int groupId, int cardId, TaskActor actor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.People).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (InReview(card) is { Success: false } notInReview)
            {
                return notInReview;
            }
            if (await Notify.EmployeeForUserAsync(db, groupId, actor.UserId) is not int me)
            {
                return Result.Fail("You're not in this group.");
            }
            if (await SomeoneElseReviewingAsync(db, card, me) is { Success: false } taken)
            {
                return taken;
            }
            if (card.ReviewerId == me)
            {
                return Result.Ok();
            }
            ReviewStage stage = card.ReviewStage!.Value;
            if (ReviewersFor(card, stage, await ActivePeopleAsync(db, groupId)).All(e => e.Id != me))
            {
                return Result.Fail(NotYourReview(card, stage, me));
            }

            card.ReviewerId = me;
            Log(db, card, $"Picked up the {StageName(stage).ToLowerInvariant()}");
            await Notify.PeopleAsync(db, groupId, card.People.Select(p => p.EmployeeId), NotificationKind.ReadyForReview,
                $"is doing the {StageName(stage).ToLowerInvariant()} of {Quote(card)}", CardLink(card.Id));
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Whoever picked up a review step lets it go (or a supervisor frees it up), so someone else can do it.</summary>
        public async Task<Result> DropReviewAsync(int groupId, int cardId, TaskActor actor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.People).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (InReview(card) is { Success: false } notInReview)
            {
                return notInReview;
            }
            if (card.ReviewerId == null)
            {
                return Result.Ok();
            }
            int? me = await Notify.EmployeeForUserAsync(db, groupId, actor.UserId);
            if (card.ReviewerId != me && !actor.IsSupervisor)
            {
                return Result.Fail("Only whoever is doing this review, or a supervisor, can let it go.");
            }

            card.ReviewerId = null;
            Log(db, card, $"Let the {StageName(card.ReviewStage!.Value).ToLowerInvariant()} go for someone else to do");
            await AskReviewersAsync(db, groupId, card);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// The reviewer is happy with the card's current step: a peer review moves it on to team review, a team review to
        /// supervisor review, and a supervisor's approval finishes it (see <see cref="ApproveWorkAsync"/>). Until then they
        /// give feedback in the comments and the people on the card fix it while it stays in that step.
        /// </summary>
        public async Task<Result> ApproveReviewAsync(int groupId, int cardId, TaskActor actor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.People).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (InReview(card) is { Success: false } notInReview)
            {
                return notInReview;
            }
            ReviewStage stage = card.ReviewStage!.Value;
            if (stage == ReviewStage.Supervisor)
            {
                return await ApproveWorkAsync(groupId, cardId, actor);
            }
            if (await Notify.EmployeeForUserAsync(db, groupId, actor.UserId) is not int me)
            {
                return Result.Fail("You're not in this group.");
            }
            // A supervisor can approve any step themselves, even one someone else picked up: they can override
            if (!actor.IsSupervisor)
            {
                if (await SomeoneElseReviewingAsync(db, card, me) is { Success: false } taken)
                {
                    return taken;
                }
                if (ReviewersFor(card, stage, await ActivePeopleAsync(db, groupId)).All(e => e.Id != me))
                {
                    return Result.Fail(NotYourReview(card, stage, me));
                }
            }

            if (stage == ReviewStage.Peer)
            {
                card.PeerReviewerId = me;
                card.PeerReviewedByName = actor.Name;
                card.ReviewStage = ReviewStage.Team;
            }
            else
            {
                card.TeamReviewerId = me;
                card.TeamReviewedByName = actor.Name;
                card.ReviewStage = ReviewStage.Supervisor;
            }
            card.ReviewerId = null;
            Log(db, card, $"Approved the {StageName(stage).ToLowerInvariant()}");
            await Notify.PeopleAsync(db, groupId, card.People.Select(p => p.EmployeeId), NotificationKind.Approved,
                $"approved the {StageName(stage).ToLowerInvariant()} of {Quote(card)}", CardLink(card.Id));
            await AskReviewersAsync(db, groupId, card);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// A supervisor overrides where a card is in its review: puts it on any step (peer, team or supervisor review),
        /// forward or back. A card that isn't in Review yet goes there, at the bottom. Whoever had picked up the step is
        /// taken off it, the approvals of the steps from <paramref name="stage"/> on are cleared (those steps are to do
        /// again), and everyone who can do the new step is told it's waiting.
        /// </summary>
        public async Task<Result> SetReviewStageAsync(int groupId, int cardId, ReviewStage stage, TaskActor actor)
        {
            if (!actor.IsSupervisor)
            {
                return Result.Fail("Only a supervisor can change a card's review step.");
            }
            if (!Enum.IsDefined(stage))
            {
                return Result.Fail("Choose peer, team or supervisor review.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.Include(t => t.People).FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (card.Column == TaskColumn.Done)
            {
                return Result.Fail("That card is finished. Put it back on the board from Completed first.");
            }
            if (card.Column == TaskColumn.Review && card.ReviewStage == stage)
            {
                return Result.Ok();
            }

            TaskColumn from = card.Column;
            if (from != TaskColumn.Review)
            {
                await PlaceAsync(db, card, TaskColumn.Review, int.MaxValue);
                if (!card.IsApproved)
                {
                    await ApproveAsync(db, groupId, card, actor, $"Approved the story by moving it from {ColumnName(from)} to Review");
                }
                ClearReview(card);
            }
            if (stage <= ReviewStage.Peer)
            {
                card.PeerReviewerId = null;
                card.PeerReviewedByName = null;
            }
            if (stage <= ReviewStage.Team)
            {
                card.TeamReviewerId = null;
                card.TeamReviewedByName = null;
            }
            card.ReviewStage = stage;
            card.ReviewerId = null;
            Log(db, card, from == TaskColumn.Review
                ? $"Put it on {StageName(stage).ToLowerInvariant()}"
                : $"Moved it from {ColumnName(from)} to Review, on {StageName(stage).ToLowerInvariant()}");
            await AskReviewersAsync(db, groupId, card);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        // ---------- what supervisors need to look at ----------

        /// <summary>
        /// Everything waiting on a supervisor, oldest first: finished work in Review, and stories that need approving
        /// before they can go into the sprint. With <paramref name="forSupervisorId"/>, only that supervisor's cards and
        /// cards nobody supervises yet. With <paramref name="includeNeedsStory"/>, also cards still waiting for someone to
        /// write their story (nothing to approve yet).
        /// </summary>
        public async Task<List<ReviewItem>> GetReviewQueueAsync(int groupId, int? forSupervisorId = null, bool includeNeedsStory = false)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<TaskCard> cards = await db.TaskCards.AsNoTracking()
                .Include(t => t.People).ThenInclude(p => p.Employee)
                .Include(t => t.Supervisor)
                .Where(t => t.GroupId == groupId &&
                            ((t.Column == TaskColumn.Review && (t.ReviewStage == null || t.ReviewStage == ReviewStage.Supervisor)) ||
                             (t.Column == TaskColumn.Backlog && !t.IsApproved)) &&
                            (forSupervisorId == null || t.SupervisorId == null || t.SupervisorId == forSupervisorId))
                .ToListAsync();
            if (cards.Count == 0)
            {
                return [];
            }

            List<int> ids = cards.Select(c => c.Id).ToList();

            // When each card last went into Review (from its history)
            var movedIn = (await db.TaskEvents
                    .Where(e => ids.Contains(e.TaskCardId) && e.Text.EndsWith(" to Review"))
                    .Select(e => new { e.TaskCardId, e.CreatedOn })
                    .ToListAsync())
                .GroupBy(e => e.TaskCardId)
                .ToDictionary(g => g.Key, g => g.Max(e => e.CreatedOn));

            // How many documents each card has to look at
            Dictionary<int, int> documents = (await db.TaskAttachments
                    .Where(a => ids.Contains(a.TaskCardId) && a.ContentType == "text/html")
                    .Select(a => a.TaskCardId)
                    .ToListAsync())
                .GroupBy(id => id)
                .ToDictionary(g => g.Key, g => g.Count());

            // A story can only be approved once it's written
            cards = cards.Where(c => c.Column == TaskColumn.Review || HasStory(c) || includeNeedsStory).ToList();

            return cards
                .Select(c => new ReviewItem(
                    c,
                    c.Column == TaskColumn.Review ? ReviewKind.Work : HasStory(c) ? ReviewKind.Story : ReviewKind.NeedsStory,
                    c.Column == TaskColumn.Review && movedIn.TryGetValue(c.Id, out DateTimeOffset when) ? when : c.LastUpdatedOn ?? c.CreatedOn,
                    documents.GetValueOrDefault(c.Id)))
                .OrderBy(r => r.Kind)       // finished work first
                .ThenBy(r => r.WaitingSince) // then whatever has waited longest
                .ToList();
        }

        // ---------- comments ----------

        /// <summary>
        /// Adds a comment (anyone in the group, on any card, finished ones too), with up to
        /// <see cref="MaxFilesPerComment"/> pictures or files. A comment can be just files, with no text.
        /// A <paramref name="supervisorNote"/> goes in the card's "Supervisor comments" section; only supervisors
        /// (<paramref name="bySupervisor"/>) can write those.
        /// </summary>
        public async Task<Result> AddCommentAsync(int groupId, int cardId, string text, IReadOnlyList<NewFile> files = null,
            bool supervisorNote = false, bool bySupervisor = false)
        {
            if (supervisorNote && !bySupervisor)
            {
                return Result.Fail("Only supervisors can add supervisor comments.");
            }
            text = text?.Trim() ?? "";
            files ??= [];
            if (text.Length == 0 && files.Count == 0)
            {
                return Result.Fail("Write a comment first.");
            }
            if (text.Length > MaxComment)
            {
                return Result.Fail($"Keep comments under {MaxComment} characters.");
            }
            if (files.Count > MaxFilesPerComment)
            {
                return Result.Fail($"A comment can have up to {MaxFilesPerComment} files.");
            }
            foreach (NewFile file in files)
            {
                Result check = CheckFile(file);
                if (!check.Success)
                {
                    return check;
                }
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.AsNoTracking().FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }

            // @mentioned people hear about it as a mention; everyone else on the card (and whoever wrote it) as a comment
            string said = text.Length > 0 ? text : string.Join(", ", files.Select(f => f.Name));
            // Supervisor comments show at the top of the card; ordinary ones on its Comments tab
            string link = supervisorNote ? CardLink(cardId) : CardLink(cardId, "comments");
            string commented = supervisorNote ? $"left a supervisor comment on {Quote(card)}" : $"commented on {Quote(card)}";
            List<int> mentioned = await Notify.MentionedAsync(db, groupId, text);
            await Notify.PeopleAsync(db, groupId, mentioned, NotificationKind.Mention, $"mentioned you on {Quote(card)}", link, said);
            List<int> following = await PeopleOnAsync(db, cardId);
            if (await Notify.EmployeeForUserAsync(db, groupId, card.CreatedById) is int writer)
            {
                following.Add(writer);
            }
            await Notify.PeopleAsync(db, groupId, following.Except(mentioned), NotificationKind.Comment, commented, link, said);

            var comment = new TaskComment { TaskCardId = cardId, Text = text, IsSupervisorNote = supervisorNote };
            foreach (NewFile file in files)
            {
                comment.Attachments.Add(ToAttachment(cardId, file));
            }
            db.TaskComments.Add(comment);
            await db.SaveChangesAsync();
            if (comment.Attachments.Count > 0)
            {
                // Its files go into Docs too, in the card's folder
                await DocService.CardFilesAddedAsync(db, card, comment.Attachments);
                await db.SaveChangesAsync();
            }
            return Result.Ok();
        }

        /// <summary>
        /// Deletes a comment (and any files on it). Supervisors can delete any comment; everyone else only their own.
        /// </summary>
        public async Task<Result> DeleteCommentAsync(int groupId, int commentId, TaskActor actor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskComment comment = await db.TaskComments.Include(c => c.TaskCard)
                .FirstOrDefaultAsync(c => c.Id == commentId && c.TaskCard.GroupId == groupId);
            if (comment == null)
            {
                return Result.Ok(); // already gone
            }
            if (!actor.IsSupervisor && comment.CreatedById != actor.UserId)
            {
                return Result.Fail("You can only delete your own comments.");
            }

            List<TaskAttachment> files = await FileStubsAsync(db, db.TaskAttachments.Where(a => a.TaskCommentId == commentId));
            db.TaskAttachments.RemoveRange(files);
            await DocService.CardFilesRemovedAsync(db, files.Select(f => f.Id).ToList());
            db.TaskComments.Remove(comment);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        // ---------- pictures, files and links ----------

        /// <summary>The kinds of file that can be added, by the end of their name.</summary>
        private static readonly Dictionary<string, string> FileTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".gif"] = "image/gif",
            [".webp"] = "image/webp",
            [".pdf"] = "application/pdf",
            [".html"] = "text/html",
            [".htm"] = "text/html",
            [".txt"] = "text/plain",
            [".log"] = "text/plain",
            [".md"] = "text/markdown",
            [".csv"] = "text/csv",
            [".json"] = "application/json",
            [".zip"] = "application/zip",
            [".doc"] = "application/msword",
            [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            [".xls"] = "application/vnd.ms-excel",
            [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            [".ppt"] = "application/vnd.ms-powerpoint",
            [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation"
        };

        /// <summary>The kinds of file that can be added, for the file picker (".jpg,.png,...").</summary>
        public static string AcceptedFiles => string.Join(",", FileTypes.Keys);

        /// <summary>The file's type from the end of its name ("report.pdf" → "application/pdf"), or null if it can't be added.</summary>
        public static string FileType(string name) =>
            FileTypes.TryGetValue(System.IO.Path.GetExtension(name ?? ""), out string type) ? type : null;

        /// <summary>
        /// The name itself if nothing in <paramref name="taken"/> has it (big or small letters don't matter), otherwise the
        /// next free "name (2).ext", "name (3).ext"...
        /// </summary>
        public static string FreeName(string name, IEnumerable<string> taken)
        {
            var used = new HashSet<string>(taken ?? [], StringComparer.OrdinalIgnoreCase);
            if (!used.Contains(name))
            {
                return name;
            }
            string ext = System.IO.Path.GetExtension(name);
            string stem = System.Text.RegularExpressions.Regex.Replace(name[..^ext.Length], @" \(\d+\)$", "");
            for (int n = 2; ; n++)
            {
                string candidate = $"{stem} ({n}){ext}";
                if (!used.Contains(candidate))
                {
                    return candidate;
                }
            }
        }

        /// <summary>A card's pictures, files and links, oldest first, without the file data (that's fetched by its own address).</summary>
        private static IQueryable<TaskAttachment> AttachmentList(IApplicationDbContext db, IQueryable<TaskAttachment> source) =>
            source.OrderBy(a => a.Id).Select(a => new TaskAttachment
            {
                Id = a.Id,
                TaskCardId = a.TaskCardId,
                TaskCommentId = a.TaskCommentId,
                Name = a.Name,
                Url = a.Url,
                ContentType = a.ContentType,
                CreatedById = a.CreatedById,
                CreatedByName = a.CreatedByName,
                CreatedOn = a.CreatedOn,
                LastUpdatedOn = a.LastUpdatedOn
            });

        /// <summary>Just enough of each file to delete it (not its data).</summary>
        private static async Task<List<TaskAttachment>> FileStubsAsync(IApplicationDbContext db, IQueryable<TaskAttachment> files) =>
            (await files.Select(a => new { a.Id, a.TaskCardId, a.TaskCommentId }).ToListAsync())
                .Select(a => new TaskAttachment { Id = a.Id, TaskCardId = a.TaskCardId, TaskCommentId = a.TaskCommentId })
                .ToList();

        private static Result CheckFile(NewFile file)
        {
            if (file?.Data == null || file.Data.Length == 0)
            {
                return Result.Fail("That file is empty.");
            }
            if (file.Data.Length > MaxFileBytes)
            {
                return Result.Fail($"“{file.Name}” is too big. Files can be up to {MaxFileBytes / 1_000_000} MB.");
            }
            if (FileType(file.Name) == null)
            {
                return Result.Fail($"“{file.Name}” can't be added. Pictures, HTML documents, PDFs, Office files, text and zip files can.");
            }
            return Result.Ok();
        }

        private static TaskAttachment ToAttachment(int cardId, NewFile file) => new()
        {
            TaskCardId = cardId,
            Name = Clip(file.Name.Trim(), MaxAttachmentName),
            Data = file.Data,
            ContentType = FileType(file.Name)
        };

        /// <summary>Adds a picture (already shrunk in the browser) or a file to a card.</summary>
        public async Task<Result> AddFileAsync(int groupId, int cardId, NewFile file)
        {
            Result check = CheckFile(file);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (card.Column == TaskColumn.Done)
            {
                return Finished;
            }
            if (await db.TaskAttachments.CountAsync(a => a.TaskCardId == cardId && a.TaskCommentId == null && a.Url == null) >= MaxFilesPerCard)
            {
                return Result.Fail($"A card can have up to {MaxFilesPerCard} pictures and files.");
            }

            // Never two files with one name on a card (the pop-up asks first; this is the backstop): "plan (2).pdf"
            List<string> names = await db.TaskAttachments
                .Where(a => a.TaskCardId == cardId && a.TaskCommentId == null && a.Url == null)
                .Select(a => a.Name)
                .ToListAsync();
            TaskAttachment added = ToAttachment(cardId, file);
            added.Name = FreeName(added.Name, names);
            db.TaskAttachments.Add(added);
            Log(db, card, $"Added “{added.Name}”");
            await db.SaveChangesAsync();
            // A copy goes into Docs, in the card's folder
            await DocService.CardFilesAddedAsync(db, card, [added]);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// Puts a newer version of a file on a card in place of the old one (whoever added it, anyone on the card, or a
        /// supervisor can). The old one stays in Docs as an earlier version.
        /// </summary>
        public async Task<Result> ReplaceFileAsync(int groupId, int attachmentId, NewFile file, TaskActor actor)
        {
            Result check = CheckFile(file);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskAttachment old = await db.TaskAttachments.Include(a => a.TaskCard)
                .FirstOrDefaultAsync(a => a.Id == attachmentId && a.TaskCard.GroupId == groupId);
            if (old == null || old.Url != null)
            {
                return Result.Fail("That file could not be found. It may have been removed.");
            }
            TaskCard card = old.TaskCard;
            if (card.Column == TaskColumn.Done)
            {
                return Finished;
            }
            bool onCard = await db.TaskCardPeople.AnyAsync(p => p.TaskCardId == card.Id && p.Employee.UserId == actor.UserId);
            if (!actor.IsSupervisor && old.CreatedById != actor.UserId && !onCard)
            {
                return Result.Fail("Only whoever added it, the people on the card, or a supervisor can replace it.");
            }

            string oldName = old.Name;
            TaskAttachment newer = ToAttachment(card.Id, file);
            old.Name = newer.Name;
            old.Data = newer.Data;
            old.ContentType = newer.ContentType;
            Log(db, card, oldName == old.Name ? $"Put in a newer version of “{old.Name}”" : $"Replaced “{oldName}” with “{old.Name}”");
            await db.SaveChangesAsync();
            await DocService.CardFileReplacedAsync(db, card, old, oldName);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Adds a link to a card. The name is optional (the address is shown instead).</summary>
        public async Task<Result> AddLinkAsync(int groupId, int cardId, string url, string name)
        {
            url = url?.Trim() ?? "";
            if (url.Length == 0)
            {
                return Result.Fail("Paste the link's address.");
            }
            if (!url.Contains("://"))
            {
                url = "https://" + url; // "github.com/..." works too
            }
            if (url.Length > MaxUrl ||
                !Uri.TryCreate(url, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return Result.Fail("That doesn't look like a web address. It should start with https://");
            }
            name = string.IsNullOrWhiteSpace(name) ? uri.Host + uri.AbsolutePath.TrimEnd('/') : name.Trim();
            name = Clip(name, MaxAttachmentName);

            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return NotFound;
            }
            if (card.Column == TaskColumn.Done)
            {
                return Finished;
            }
            if (await db.TaskAttachments.CountAsync(a => a.TaskCardId == cardId && a.Url != null) >= MaxLinksPerCard)
            {
                return Result.Fail($"A card can have up to {MaxLinksPerCard} links.");
            }

            db.TaskAttachments.Add(new TaskAttachment { TaskCardId = cardId, Name = name, Url = uri.ToString() });
            Log(db, card, $"Added the link “{name}”");
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Removes a picture, file or link: whoever added it, anyone on the card, or a supervisor can.</summary>
        public async Task<Result> DeleteAttachmentAsync(int groupId, int attachmentId, TaskActor actor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            var found = await db.TaskAttachments
                .Where(a => a.Id == attachmentId && a.TaskCard.GroupId == groupId)
                .Select(a => new { a.Id, a.Name, a.Url, a.CreatedById, a.TaskCardId, a.TaskCard.Column })
                .FirstOrDefaultAsync();
            if (found == null)
            {
                return Result.Ok(); // already gone
            }
            if (found.Column == TaskColumn.Done)
            {
                return Finished;
            }
            // Whoever added it, anyone on the card, or a supervisor
            bool onCard = await db.TaskCardPeople.AnyAsync(p => p.TaskCardId == found.TaskCardId && p.Employee.UserId == actor.UserId);
            if (!actor.IsSupervisor && found.CreatedById != actor.UserId && !onCard)
            {
                return Result.Fail("Only whoever added it, the people on the card, or a supervisor can remove it.");
            }

            await db.TaskAttachments.Where(a => a.Id == found.Id).ExecuteDeleteAsync();
            // Its copy in Docs goes too, unless approved
            await DocService.CardFilesRemovedAsync(db, [found.Id]);
            db.TaskEvents.Add(new TaskEvent
            {
                TaskCardId = found.TaskCardId,
                Text = found.Url == null ? $"Removed “{found.Name}”" : $"Removed the link “{found.Name}”"
            });
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// Removes several pictures, files and links from a card at once. Each one goes only if this person could remove it
        /// on its own; the rest are left, and counted.
        /// </summary>
        public async Task<(Result Result, int Removed, int Left)> DeleteAttachmentsAsync(int groupId, int cardId, IReadOnlyCollection<int> attachmentIds, TaskActor actor)
        {
            attachmentIds ??= [];
            await using IApplicationDbContext db = _dbFactory.Create();
            TaskCard card = await db.TaskCards.FirstOrDefaultAsync(t => t.Id == cardId && t.GroupId == groupId);
            if (card == null)
            {
                return (NotFound, 0, 0);
            }
            if (card.Column == TaskColumn.Done)
            {
                return (Finished, 0, 0);
            }

            var found = await db.TaskAttachments
                .Where(a => a.TaskCardId == cardId && attachmentIds.Contains(a.Id))
                .Select(a => new { a.Id, a.Name, a.Url, a.CreatedById })
                .ToListAsync();
            bool onCard = await db.TaskCardPeople.AnyAsync(p => p.TaskCardId == cardId && p.Employee.UserId == actor.UserId);
            var goes = found.Where(a => actor.IsSupervisor || onCard || a.CreatedById == actor.UserId).ToList();
            if (goes.Count == 0)
            {
                return found.Count == 0
                    ? (Result.Ok(), 0, 0) // already gone
                    : (Result.Fail("Only whoever added them, the people on the card, or a supervisor can remove them."), 0, found.Count);
            }

            List<int> ids = goes.Select(a => a.Id).ToList();
            await db.TaskAttachments.Where(a => ids.Contains(a.Id)).ExecuteDeleteAsync();
            // Their copies in Docs go too, unless approved
            await DocService.CardFilesRemovedAsync(db, ids);
            Log(db, card, Clip(goes.Count == 1
                ? (goes[0].Url == null ? $"Removed “{goes[0].Name}”" : $"Removed the link “{goes[0].Name}”")
                : $"Removed {goes.Count} pictures, files and links: " + string.Join(", ", goes.Select(a => $"“{a.Name}”")), 500));
            await db.SaveChangesAsync();
            return (Result.Ok(), goes.Count, found.Count - goes.Count);
        }

        /// <summary>
        /// A picture or file, for its address: what's in it, its type and its name. Only for someone in the card's group
        /// (the caller passes the groups they're in).
        /// </summary>
        public async Task<(byte[] Data, string ContentType, string Name)?> GetFileAsync(int attachmentId, IReadOnlyCollection<int> viewerGroupIds)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            var file = await db.TaskAttachments.AsNoTracking()
                .Where(a => a.Id == attachmentId && a.Data != null && viewerGroupIds.Contains(a.TaskCard.GroupId))
                .Select(a => new { a.Data, a.ContentType, a.Name })
                .FirstOrDefaultAsync();
            return file == null ? null : (file.Data, file.ContentType, file.Name);
        }

        /// <summary>Where a notification about a card takes you: the board, with the card open.</summary>
        public static string CardLink(int cardId, string tab = null) => tab == null ? $"board?card={cardId}" : $"board?card={cardId}&tab={tab}";

        private static string Quote(TaskCard card) => $"“{card.Title}”";

        private static async Task<List<int>> PeopleOnAsync(IApplicationDbContext db, int cardId) =>
            await db.TaskCardPeople.Where(p => p.TaskCardId == cardId).Select(p => p.EmployeeId).ToListAsync();

        private static string Clip(string s, int max) => s.Length <= max ? s : s[..max];

        // ---------- helpers ----------

        private static readonly Result Finished = Result.Fail("That card is finished. A supervisor can put it back on the board to change it.");

        /// <summary>Adds a line to the card's history (who and when are filled in automatically).</summary>
        private static void Log(IApplicationDbContext db, TaskCard card, string text) =>
            db.TaskEvents.Add(new TaskEvent { TaskCard = card, Text = text });

        /// <summary>"a, b and c".</summary>
        private static string JoinAnd(List<string> parts) =>
            parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];

        /// <summary>Whether the story has been written (all three parts, for the template).</summary>
        public static bool HasStory(TaskCard card) => card.StoryStyle == StoryStyle.WhoWhatWhy
            ? !string.IsNullOrWhiteSpace(card.Who) && !string.IsNullOrWhiteSpace(card.What) && !string.IsNullOrWhiteSpace(card.Why)
            : !string.IsNullOrWhiteSpace(card.Story);

        /// <summary>The story as one line of text, e.g. "As a supervisor, I want…, so that…".</summary>
        public static string StoryText(TaskCard card) => card.StoryStyle == StoryStyle.WhoWhatWhy
            ? HasStory(card) ? $"As {Article(card.Who)}, I want {card.What.Trim()}, so that {card.Why.Trim()}" : ""
            : card.Story?.Trim() ?? "";

        // "As a supervisor" / "As an employee" / "As the front desk": only adds "a"/"an" if they didn't write one
        private static string Article(string who)
        {
            who = who.Trim();
            string lower = who.ToLowerInvariant();
            if (lower.StartsWith("a ") || lower.StartsWith("an ") || lower.StartsWith("the ") || lower.StartsWith("my ") || lower.StartsWith("our "))
            {
                return who;
            }
            return ("aeiou".Contains(lower[0]) ? "an " : "a ") + who;
        }

        private static readonly Result NotFound = Result.Fail("That card could not be found. It may have been deleted.");

        private static Result Check(TaskInput input, bool storyOptional = false)
        {
            string title = input.Title?.Trim() ?? "";
            if (title.Length == 0)
            {
                return Result.Fail("Give the card a title.");
            }
            if (title.Length > MaxTitle)
            {
                return Result.Fail($"Keep the title under {MaxTitle} characters.");
            }
            if ((input.Story?.Length ?? 0) > MaxStory)
            {
                return Result.Fail($"Keep the story under {MaxStory} characters.");
            }
            if (new[] { input.Who, input.What, input.Why }.Any(s => (s?.Length ?? 0) > MaxPart))
            {
                return Result.Fail($"Keep each part of the story under {MaxPart} characters.");
            }
            // Every card needs its story (supervisors approve the story, so there has to be one)
            bool written = input.Style == StoryStyle.WhoWhatWhy
                ? !string.IsNullOrWhiteSpace(input.Who) && !string.IsNullOrWhiteSpace(input.What) && !string.IsNullOrWhiteSpace(input.Why)
                : !string.IsNullOrWhiteSpace(input.Story);
            if (!written && !storyOptional)
            {
                return Result.Fail(input.Style == StoryStyle.WhoWhatWhy
                    ? "Fill in the who, what and why of the story."
                    : "Write the story: who it's for, what needs doing, and why it matters.");
            }
            if (input.Weight is { } w && (w < 1 || w > MaxWeight))
            {
                return Result.Fail($"Weight goes from 1 to {MaxWeight}.");
            }
            return Result.Ok();
        }

        private static void Apply(TaskCard card, TaskInput input)
        {
            card.Title = input.Title.Trim();
            card.StoryStyle = input.Style;
            card.Story = Blank(input.Story);
            card.Who = Blank(input.Who);
            card.What = Blank(input.What);
            card.Why = Blank(input.Why);
            card.Priority = input.Priority;
            card.DueDate = input.DueDate;
            card.Weight = input.Weight;
        }

        private static string Blank(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        /// <summary>
        /// The people from the list who are active in the group (anyone else is ignored). With workersOnly, supervisors are
        /// left out too: they supervise cards rather than being put on them.
        /// </summary>
        private static async Task<HashSet<int>> InGroupAsync(IApplicationDbContext db, int groupId, IReadOnlyCollection<int> ids, bool workersOnly = false)
        {
            if (ids == null || ids.Count == 0)
            {
                return [];
            }
            List<int> found = await db.Employees
                .Where(e => e.GroupId == groupId && e.IsActive && ids.Contains(e.Id) && !(workersOnly && e.IsBoss))
                .Select(e => e.Id)
                .ToListAsync();
            return found.ToHashSet();
        }

        /// <summary>Puts a card into a column at a position, closing the gap it left and renumbering both columns.</summary>
        private static async Task PlaceAsync(IApplicationDbContext db, TaskCard card, TaskColumn to, int index)
        {
            if (card.Column != to)
            {
                await CloseGapAsync(db, card);
            }

            List<TaskCard> column = await db.TaskCards
                .Where(t => t.GroupId == card.GroupId && t.Column == to && t.Id != card.Id)
                .OrderBy(t => t.Position)
                .ToListAsync();

            column.Insert(Math.Clamp(index, 0, column.Count), card);
            card.Column = to;
            for (int i = 0; i < column.Count; i++)
            {
                column[i].Position = i;
            }
        }

        /// <summary>Renumbers the card's old column without it, so there are no gaps.</summary>
        private static async Task CloseGapAsync(IApplicationDbContext db, TaskCard card)
        {
            List<TaskCard> rest = await db.TaskCards
                .Where(t => t.GroupId == card.GroupId && t.Column == card.Column && t.Id != card.Id)
                .OrderBy(t => t.Position)
                .ToListAsync();
            for (int i = 0; i < rest.Count; i++)
            {
                rest[i].Position = i;
            }
        }
    }
}
