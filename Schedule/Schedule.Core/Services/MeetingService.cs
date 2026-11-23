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
    /// <summary>Everything someone fills in when creating or editing a meeting.</summary>
    public record MeetingInput(
        string Title,
        string Description,
        string Location,
        MeetingType Type,
        DateOnly Date,
        TimeOnly StartTime,
        TimeOnly EndTime,
        IReadOnlyCollection<int> AttendeeIds);

    /// <summary>
    /// Meetings and events. Anyone in a group can create one; supervisors can change any meeting, and everyone else
    /// only the meetings they created.
    /// </summary>
    public class MeetingService
    {
        private readonly IApplicationDbContextFactory _dbFactory;

        public MeetingService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>
        /// A group's meetings in the week starting <paramref name="weekStart"/>, with their attendees.
        /// Pass <paramref name="attendeeId"/> to only get meetings that person is invited to;
        /// leave it empty to get every meeting (for supervisors). <paramref name="orCreatedBy"/> (a sign-in account id)
        /// also includes meetings that person created, even if they didn't invite themselves.
        /// </summary>
        public Task<List<Meeting>> GetWeekAsync(int groupId, DateOnly weekStart, int? attendeeId, string orCreatedBy = null)
        {
            weekStart = ScheduleService.WeekStartOf(weekStart);
            return GetRangeAsync(groupId, weekStart, weekStart.AddDays(6), attendeeId, orCreatedBy);
        }

        /// <summary>
        /// A group's meetings between <paramref name="from"/> and <paramref name="to"/> (both included), with attendees.
        /// Pass <paramref name="attendeeId"/> to only get meetings that person was invited to.
        /// </summary>
        public async Task<List<Meeting>> GetRangeAsync(int groupId, DateOnly from, DateOnly to, int? attendeeId, string orCreatedBy = null)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            IQueryable<Meeting> query = db.Meetings
                .Include(m => m.Attendees).ThenInclude(a => a.Employee)
                .Where(m => m.GroupId == groupId && m.Date >= from && m.Date <= to);

            if (attendeeId != null)
            {
                query = query.Where(m => m.Attendees.Any(a => a.EmployeeId == attendeeId) || (orCreatedBy != null && m.CreatedById == orCreatedBy));
            }

            return await query.OrderBy(m => m.Date).ThenBy(m => m.StartTime).ToListAsync();
        }

        private static string Invite(Meeting m) =>
            $"invited you to “{m.Title}” on {m.Date:ddd, MMM d} at {(m.StartTime.Minute == 0 ? m.StartTime.ToString("h tt") : m.StartTime.ToString("h:mm tt"))}";

        /// <summary>Where a meeting notification takes you: My Schedule, on that day.</summary>
        private static string MeetingLink(Meeting m) => $"my-schedule?date={m.Date:yyyy-MM-dd}";

        public async Task<Result> CreateAsync(int groupId, MeetingInput input)
        {
            Result check = Validate(input);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            HashSet<int> invited = await InGroupAsync(db, groupId, input.AttendeeIds);
            if (invited.Count == 0)
            {
                return Result.Fail("Invite at least one person.");
            }

            var meeting = new Meeting { GroupId = groupId };
            Apply(meeting, input);
            meeting.Attendees = invited.Select(id => new MeetingAttendee { EmployeeId = id }).ToList();
            await Notify.PeopleAsync(db, groupId, invited, NotificationKind.MeetingInvite, Invite(meeting), MeetingLink(meeting));

            db.Meetings.Add(meeting);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// Changes a meeting. Pass <paramref name="onlyIfCreatedBy"/> (a sign-in account id) for someone who isn't a supervisor:
        /// they can only change meetings they created.
        /// </summary>
        public async Task<Result> UpdateAsync(int groupId, int meetingId, MeetingInput input, string onlyIfCreatedBy = null)
        {
            Result check = Validate(input);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            Meeting meeting = await db.Meetings
                .Include(m => m.Attendees)
                .FirstOrDefaultAsync(m => m.Id == meetingId && m.GroupId == groupId);
            if (meeting == null)
            {
                return Result.Fail("That meeting could not be found.");
            }
            if (onlyIfCreatedBy != null && meeting.CreatedById != onlyIfCreatedBy)
            {
                return Result.Fail(NotYours);
            }

            HashSet<int> wanted = await InGroupAsync(db, groupId, input.AttendeeIds);
            if (wanted.Count == 0)
            {
                return Result.Fail("Invite at least one person.");
            }

            Apply(meeting, input);

            // Remove people who are no longer invited, add people who are newly invited
            meeting.Attendees.RemoveAll(a => !wanted.Contains(a.EmployeeId));
            List<int> newlyInvited = wanted.Where(id => meeting.Attendees.All(a => a.EmployeeId != id)).ToList();
            foreach (int id in wanted.Where(id => meeting.Attendees.All(a => a.EmployeeId != id)))
            {
                meeting.Attendees.Add(new MeetingAttendee { EmployeeId = id });
            }
            await Notify.PeopleAsync(db, groupId, newlyInvited, NotificationKind.MeetingInvite, Invite(meeting), MeetingLink(meeting));

            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Deletes a meeting (with the same <paramref name="onlyIfCreatedBy"/> rule as <see cref="UpdateAsync"/>).</summary>
        public async Task<Result> DeleteAsync(int groupId, int meetingId, string onlyIfCreatedBy = null)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Meeting meeting = await db.Meetings.FirstOrDefaultAsync(m => m.Id == meetingId && m.GroupId == groupId);
            if (meeting == null)
            {
                return Result.Fail("That meeting could not be found.");
            }
            if (onlyIfCreatedBy != null && meeting.CreatedById != onlyIfCreatedBy)
            {
                return Result.Fail(NotYours);
            }

            db.Meetings.Remove(meeting);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        // ---------- helpers ----------

        private const string NotYours = "Only the person who created this meeting, or a supervisor, can change it.";

        /// <summary>Only people who are actually in this group can be invited.</summary>
        private static async Task<HashSet<int>> InGroupAsync(IApplicationDbContext db, int groupId, IEnumerable<int> employeeIds)
        {
            var ids = employeeIds.Distinct().ToList();
            List<int> members = await db.Employees
                .Where(e => e.GroupId == groupId && ids.Contains(e.Id))
                .Select(e => e.Id)
                .ToListAsync();
            return members.ToHashSet();
        }

        private static Result Validate(MeetingInput input)
        {
            if (string.IsNullOrWhiteSpace(input.Title))
            {
                return Result.Fail("Give the meeting a title.");
            }
            if (input.EndTime <= input.StartTime)
            {
                return Result.Fail("End time must be after the start time.");
            }
            if (input.AttendeeIds.Count == 0)
            {
                return Result.Fail("Invite at least one person.");
            }
            return Result.Ok();
        }

        private static void Apply(Meeting meeting, MeetingInput input)
        {
            meeting.Title = input.Title.Trim();
            meeting.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
            meeting.Location = string.IsNullOrWhiteSpace(input.Location) ? null : input.Location.Trim();
            meeting.Type = input.Type;
            meeting.Date = input.Date;
            meeting.StartTime = input.StartTime;
            meeting.EndTime = input.EndTime;
        }
    }
}
