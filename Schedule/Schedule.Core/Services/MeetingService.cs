using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Entities.Common;
using Byui.Schedule.Core.Entities.Enums;
using Microsoft.EntityFrameworkCore;

namespace Byui.Schedule.Core.Services
{
    /// <summary>Everything a boss fills in when creating or editing a meeting.</summary>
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
    /// Meetings and events that bosses add.
    /// </summary>
    public class MeetingService
    {
        private readonly IApplicationDbContext _db;

        public MeetingService(IApplicationDbContext db)
        {
            _db = db;
        }

        /// <summary>
        /// Meetings in the week starting <paramref name="weekStart"/>, with their attendees.
        /// Pass <paramref name="attendeeId"/> to only get meetings that person is invited to;
        /// leave it empty to get every meeting (for bosses).
        /// </summary>
        public Task<List<Meeting>> GetWeekAsync(DateOnly weekStart, int? attendeeId)
        {
            weekStart = ScheduleService.WeekStartOf(weekStart);
            return GetRangeAsync(weekStart, weekStart.AddDays(6), attendeeId);
        }

        /// <summary>
        /// Meetings between <paramref name="from"/> and <paramref name="to"/> (both included), with attendees.
        /// Pass <paramref name="attendeeId"/> to only get meetings that person was invited to.
        /// </summary>
        public Task<List<Meeting>> GetRangeAsync(DateOnly from, DateOnly to, int? attendeeId)
        {
            IQueryable<Meeting> query = _db.Meetings
                .Include(m => m.Attendees).ThenInclude(a => a.Employee)
                .Where(m => m.Date >= from && m.Date <= to);

            if (attendeeId != null)
            {
                query = query.Where(m => m.Attendees.Any(a => a.EmployeeId == attendeeId));
            }

            return query.OrderBy(m => m.Date).ThenBy(m => m.StartTime).ToListAsync();
        }

        public async Task<Result> CreateAsync(MeetingInput input)
        {
            Result check = Validate(input);
            if (!check.Success)
            {
                return check;
            }

            var meeting = new Meeting();
            Apply(meeting, input);
            meeting.Attendees = input.AttendeeIds.Distinct()
                .Select(id => new MeetingAttendee { EmployeeId = id })
                .ToList();

            _db.Meetings.Add(meeting);
            await _db.SaveChangesAsync();
            return Result.Ok();
        }

        public async Task<Result> UpdateAsync(int meetingId, MeetingInput input)
        {
            Result check = Validate(input);
            if (!check.Success)
            {
                return check;
            }

            Meeting meeting = await _db.Meetings
                .Include(m => m.Attendees)
                .FirstOrDefaultAsync(m => m.Id == meetingId);
            if (meeting == null)
            {
                return Result.Fail("That meeting could not be found.");
            }

            Apply(meeting, input);

            // Remove people who are no longer invited, add people who are newly invited
            var wanted = input.AttendeeIds.ToHashSet();
            meeting.Attendees.RemoveAll(a => !wanted.Contains(a.EmployeeId));
            foreach (int id in wanted.Where(id => meeting.Attendees.All(a => a.EmployeeId != id)))
            {
                meeting.Attendees.Add(new MeetingAttendee { EmployeeId = id });
            }

            await _db.SaveChangesAsync();
            return Result.Ok();
        }

        public async Task<Result> DeleteAsync(int meetingId)
        {
            Meeting meeting = await _db.Meetings.FirstOrDefaultAsync(m => m.Id == meetingId);
            if (meeting == null)
            {
                return Result.Fail("That meeting could not be found.");
            }

            _db.Meetings.Remove(meeting);
            await _db.SaveChangesAsync();
            return Result.Ok();
        }

        // ---------- helpers ----------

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
