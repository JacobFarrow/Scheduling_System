using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Services
{
    /// <summary>What's typed in for the week's spiritual thought.</summary>
    public record ThoughtInput(string Thought, string Invitation, int? GivenById);

    /// <summary>
    /// The weekly spiritual thought: shared at the meeting, with an invitation everyone tries to act on that week,
    /// and a small board where people write what they did. Anyone in the group can post the week's thought; the person
    /// who posted it and supervisors can change or remove it. Everyone manages their own notes (supervisors can remove any).
    /// </summary>
    public class SpiritualThoughtService
    {
        public const int MaxThought = 1000;
        public const int MaxInvitation = 500;
        public const int MaxResponse = 1000;

        private readonly IApplicationDbContextFactory _dbFactory;

        public SpiritualThoughtService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>The thought for the week starting <paramref name="weekStart"/> with everyone's notes (oldest first), or null.</summary>
        public async Task<SpiritualThought> GetWeekAsync(int groupId, DateOnly weekStart)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            SpiritualThought thought = await db.SpiritualThoughts.AsNoTracking()
                .Include(t => t.GivenBy)
                .Include(t => t.Responses).ThenInclude(r => r.Employee)
                .FirstOrDefaultAsync(t => t.GroupId == groupId && t.WeekStart == weekStart);
            if (thought != null)
            {
                thought.Responses = thought.Responses.OrderBy(r => r.Id).ToList();
            }
            return thought;
        }

        /// <summary>Earlier weeks' thoughts, newest first, with their notes.</summary>
        public async Task<List<SpiritualThought>> GetEarlierAsync(int groupId, DateOnly beforeWeek, int count = 8)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<SpiritualThought> thoughts = await db.SpiritualThoughts.AsNoTracking()
                .Include(t => t.GivenBy)
                .Include(t => t.Responses).ThenInclude(r => r.Employee)
                .Where(t => t.GroupId == groupId && t.WeekStart < beforeWeek)
                .OrderByDescending(t => t.WeekStart)
                .Take(count)
                .ToListAsync();
            foreach (SpiritualThought t in thoughts)
            {
                t.Responses = t.Responses.OrderBy(r => r.Id).ToList();
            }
            return thoughts;
        }

        /// <summary>
        /// Posts the thought for a week, or changes it if there already is one. Changing someone else's is only for
        /// supervisors (<paramref name="userId"/> is who's doing it).
        /// </summary>
        public async Task<Result> SaveAsync(int groupId, DateOnly weekStart, ThoughtInput input, string userId, bool isSupervisor)
        {
            string thoughtText = input.Thought?.Trim() ?? "";
            string invitation = string.IsNullOrWhiteSpace(input.Invitation) ? null : input.Invitation.Trim();
            if (thoughtText.Length == 0)
            {
                return Result.Fail("Write the spiritual thought first.");
            }
            if (thoughtText.Length > MaxThought)
            {
                return Result.Fail($"Keep the thought under {MaxThought} characters.");
            }
            if (invitation?.Length > MaxInvitation)
            {
                return Result.Fail($"Keep the invitation under {MaxInvitation} characters.");
            }
            weekStart = ScheduleService.WeekStartOf(weekStart);

            await using IApplicationDbContext db = _dbFactory.Create();
            int? givenBy = input.GivenById is int id && await db.Employees.AnyAsync(e => e.Id == id && e.GroupId == groupId)
                ? id
                : null;

            SpiritualThought stored = await db.SpiritualThoughts.FirstOrDefaultAsync(t => t.GroupId == groupId && t.WeekStart == weekStart);
            if (stored == null)
            {
                stored = new SpiritualThought { GroupId = groupId, WeekStart = weekStart };
                db.SpiritualThoughts.Add(stored);
                await Notify.EveryoneAsync(db, groupId, NotificationKind.SpiritualThought, "posted this week's spiritual thought", "",
                    string.IsNullOrWhiteSpace(invitation) ? thoughtText : invitation);
            }
            else if (!isSupervisor && stored.CreatedById != userId)
            {
                return Result.Fail("Only the person who posted this week's thought, or a supervisor, can change it.");
            }

            stored.Thought = thoughtText;
            stored.Invitation = invitation;
            stored.GivenById = givenBy;
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Removes a week's thought and everyone's notes on it (the person who posted it, or a supervisor).</summary>
        public async Task<Result> DeleteAsync(int groupId, int thoughtId, string userId, bool isSupervisor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            SpiritualThought stored = await db.SpiritualThoughts.Include(t => t.Responses)
                .FirstOrDefaultAsync(t => t.Id == thoughtId && t.GroupId == groupId);
            if (stored == null)
            {
                return Result.Ok(); // already gone
            }
            if (!isSupervisor && stored.CreatedById != userId)
            {
                return Result.Fail("Only the person who posted this week's thought, or a supervisor, can remove it.");
            }

            db.ThoughtResponses.RemoveRange(stored.Responses);
            db.SpiritualThoughts.Remove(stored);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        // ---------- what people did ----------

        /// <summary>Adds someone's note on what they did about the invitation.</summary>
        public async Task<Result> AddResponseAsync(int groupId, int thoughtId, int employeeId, string text)
        {
            Result check = CheckResponse(ref text);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            if (!await db.SpiritualThoughts.AnyAsync(t => t.Id == thoughtId && t.GroupId == groupId))
            {
                return Result.Fail("That week's thought could not be found. It may have been removed.");
            }
            if (!await db.Employees.AnyAsync(e => e.Id == employeeId && e.GroupId == groupId && e.IsActive))
            {
                return Result.Fail("You're not in this group.");
            }

            db.ThoughtResponses.Add(new ThoughtResponse { SpiritualThoughtId = thoughtId, EmployeeId = employeeId, Text = text });
            await Notify.PeopleAsync(db, groupId, await Notify.MentionedAsync(db, groupId, text), NotificationKind.Mention,
                "mentioned you on the spiritual thought", "", text);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Changes your own note.</summary>
        public async Task<Result> UpdateResponseAsync(int groupId, int responseId, int employeeId, string text)
        {
            Result check = CheckResponse(ref text);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            ThoughtResponse stored = await db.ThoughtResponses
                .FirstOrDefaultAsync(r => r.Id == responseId && r.SpiritualThought.GroupId == groupId);
            if (stored == null)
            {
                return Result.Fail("That note could not be found. It may have been removed.");
            }
            if (stored.EmployeeId != employeeId)
            {
                return Result.Fail("You can only change your own notes.");
            }

            stored.Text = text;
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Removes a note: your own, or anyone's for supervisors.</summary>
        public async Task<Result> DeleteResponseAsync(int groupId, int responseId, int? employeeId, bool isSupervisor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            ThoughtResponse stored = await db.ThoughtResponses
                .FirstOrDefaultAsync(r => r.Id == responseId && r.SpiritualThought.GroupId == groupId);
            if (stored == null)
            {
                return Result.Ok(); // already gone
            }
            if (!isSupervisor && stored.EmployeeId != employeeId)
            {
                return Result.Fail("You can only remove your own notes.");
            }

            db.ThoughtResponses.Remove(stored);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        private static Result CheckResponse(ref string text)
        {
            text = text?.Trim() ?? "";
            if (text.Length == 0)
            {
                return Result.Fail("Write what you did first.");
            }
            if (text.Length > MaxResponse)
            {
                return Result.Fail($"Keep it under {MaxResponse} characters.");
            }
            return Result.Ok();
        }
    }
}
