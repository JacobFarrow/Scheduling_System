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
    /// <summary>
    /// One shift as it appears on a specific date. A recurring shift produces one of these for every week it repeats.
    /// </summary>
    public record ShiftOccurrence(int ShiftId, int EmployeeId, DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, bool IsRecurring)
    {
        public double Hours => (EndTime - StartTime).TotalHours;
    }

    /// <summary>Is someone working during a given time?</summary>
    public enum Availability
    {
        /// <summary>Their hours cover the whole time.</summary>
        Working,

        /// <summary>Their hours cover some of the time.</summary>
        Partly,

        /// <summary>They have no hours during that time.</summary>
        NotScheduled
    }

    /// <summary>
    /// When changing a recurring shift: just this week, or this week and every week after it?
    /// </summary>
    public enum ChangeScope
    {
        ThisWeekOnly,
        ThisAndFollowingWeeks
    }

    /// <summary>
    /// Everything to do with an employee's working hours.
    /// Weeks run Monday to Sunday.
    /// </summary>
    public class ScheduleService
    {
        private readonly IApplicationDbContextFactory _dbFactory;

        public ScheduleService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>The Monday of the week that <paramref name="date"/> is in.</summary>
        public static DateOnly WeekStartOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

        /// <summary>
        /// All the shifts an employee has in the week starting <paramref name="weekStart"/>,
        /// including any recurring shifts that land in that week.
        /// </summary>
        public async Task<List<ShiftOccurrence>> GetWeekAsync(int employeeId, DateOnly weekStart)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await GetOccurrencesAsync(db.Shifts.Where(s => s.EmployeeId == employeeId),
                WeekStartOf(weekStart), WeekStartOf(weekStart).AddDays(6));
        }

        /// <summary>
        /// Everyone's shifts in a group (active members, supervisors included) in the week starting <paramref name="weekStart"/>.
        /// </summary>
        public Task<List<ShiftOccurrence>> GetTeamWeekAsync(int groupId, DateOnly weekStart)
        {
            return GetTeamRangeAsync(groupId, WeekStartOf(weekStart), WeekStartOf(weekStart).AddDays(6));
        }

        /// <summary>
        /// Everyone's shifts in a group (active members, supervisors included) between <paramref name="from"/> and
        /// <paramref name="to"/> (both included). Used by the Team page's day, week and month views.
        /// </summary>
        public async Task<List<ShiftOccurrence>> GetTeamRangeAsync(int groupId, DateOnly from, DateOnly to)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await GetOccurrencesAsync(
                db.Shifts.Where(s => s.Employee.GroupId == groupId && s.Employee.IsActive), from, to);
        }

        /// <summary>
        /// A group's shifts between <paramref name="from"/> and <paramref name="to"/> (both included), for looking back.
        /// Pass <paramref name="employeeId"/> for one person, or leave it empty for everyone in the group
        /// (including people who have since left).
        /// </summary>
        public async Task<List<ShiftOccurrence>> GetRangeAsync(int groupId, int? employeeId, DateOnly from, DateOnly to)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            IQueryable<Shift> source = db.Shifts.Where(s => s.Employee.GroupId == groupId);
            if (employeeId != null)
            {
                source = source.Where(s => s.EmployeeId == employeeId);
            }

            return await GetOccurrencesAsync(source, from, to);
        }

        /// <summary>
        /// For everyone in the group with hours on <paramref name="date"/>: are they working the whole of
        /// <paramref name="start"/>–<paramref name="end"/>, part of it, or none of it?
        /// People not in the result have no hours that day (treat as <see cref="Availability.NotScheduled"/>).
        /// </summary>
        public async Task<Dictionary<int, Availability>> GetAvailabilityAsync(int groupId, DateOnly date, TimeOnly start, TimeOnly end)
        {
            List<ShiftOccurrence> week = await GetTeamWeekAsync(groupId, WeekStartOf(date));

            return week
                .Where(o => o.Date == date)
                .GroupBy(o => o.EmployeeId)
                .ToDictionary(g => g.Key, g => Covers(g.OrderBy(o => o.StartTime).ToList(), start, end));
        }

        private static Availability Covers(List<ShiftOccurrence> blocks, TimeOnly start, TimeOnly end)
        {
            if (!blocks.Any(b => b.StartTime < end && start < b.EndTime))
            {
                return Availability.NotScheduled;
            }

            // Walk forward from the start, extending through each block that continues without a gap
            TimeOnly reached = start;
            foreach (ShiftOccurrence b in blocks)
            {
                if (b.StartTime <= reached && b.EndTime > reached)
                {
                    reached = b.EndTime;
                }
            }

            return reached >= end ? Availability.Working : Availability.Partly;
        }

        /// <summary>
        /// Turns stored shifts into the actual dated blocks between <paramref name="from"/> and <paramref name="to"/>:
        /// one-offs as they are, and a copy of each recurring shift for every week it lands in.
        /// </summary>
        private static async Task<List<ShiftOccurrence>> GetOccurrencesAsync(IQueryable<Shift> source, DateOnly from, DateOnly to)
        {
            List<Shift> shifts = await source
                .Include(s => s.Skips)
                .Where(s =>
                    // one-off shifts inside the range
                    (!s.IsRecurring && s.Date >= from && s.Date <= to) ||
                    // recurring shifts that started before the range ends and hadn't ended before it began
                    (s.IsRecurring && s.Date <= to && (s.RepeatUntil == null || s.RepeatUntil >= from)))
                .ToListAsync();

            var result = new List<ShiftOccurrence>();
            foreach (Shift shift in shifts)
            {
                if (!shift.IsRecurring)
                {
                    result.Add(ToOccurrence(shift, shift.Date));
                    continue;
                }

                // Every matching weekday in the range, from the first week that touches it
                for (DateOnly weekStart = WeekStartOf(from); weekStart <= to; weekStart = weekStart.AddDays(7))
                {
                    DateOnly date = SameWeekdayInWeek(shift.Date, weekStart);
                    if (date >= from && date <= to && RecursOn(shift, date))
                    {
                        result.Add(ToOccurrence(shift, date));
                    }
                }
            }

            return result.OrderBy(o => o.Date).ThenBy(o => o.StartTime).ToList();
        }

        private static ShiftOccurrence ToOccurrence(Shift shift, DateOnly date) =>
            new(shift.Id, shift.EmployeeId, date, shift.StartTime, shift.EndTime, shift.IsRecurring);

        /// <summary>
        /// Adds a new block of hours. Set <paramref name="isRecurring"/> to repeat it every week from this date on.
        /// </summary>
        public async Task<Result> AddShiftAsync(int employeeId, DateOnly date, TimeOnly start, TimeOnly end, bool isRecurring)
        {
            Result check = await ValidateAsync(employeeId, date, start, end, ignore: null);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            db.Shifts.Add(new Shift
            {
                EmployeeId = employeeId,
                Date = date,
                StartTime = start,
                EndTime = end,
                IsRecurring = isRecurring
            });
            await db.SaveChangesAsync();

            return Result.Ok();
        }

        /// <summary>
        /// Copies the employee's one-off hours from the week before <paramref name="weekStart"/> into that week,
        /// on the same weekdays. Repeating hours are left out (they already show every week), and so is anything
        /// that would overlap hours already in the target week.
        /// </summary>
        /// <returns>How many blocks were copied, and how many were skipped because they'd overlap.</returns>
        public async Task<(int Copied, int Skipped)> CopyPreviousWeekAsync(int employeeId, DateOnly weekStart)
        {
            weekStart = WeekStartOf(weekStart);
            DateOnly previousStart = weekStart.AddDays(-7);

            List<ShiftOccurrence> previous = await GetWeekAsync(employeeId, previousStart);
            List<ShiftOccurrence> target = await GetWeekAsync(employeeId, weekStart);

            await using IApplicationDbContext db = _dbFactory.Create();
            int copied = 0, skipped = 0;
            foreach (ShiftOccurrence old in previous.Where(o => !o.IsRecurring))
            {
                DateOnly date = old.Date.AddDays(7);
                bool overlaps = target.Any(t => t.Date == date && old.StartTime < t.EndTime && t.StartTime < old.EndTime);
                if (overlaps)
                {
                    skipped++;
                    continue;
                }

                db.Shifts.Add(new Shift
                {
                    EmployeeId = employeeId,
                    Date = date,
                    StartTime = old.StartTime,
                    EndTime = old.EndTime
                });
                // Count it as there now, so two copied blocks can't overlap each other either
                target.Add(old with { ShiftId = 0, Date = date });
                copied++;
            }

            if (copied > 0)
            {
                await db.SaveChangesAsync();
            }

            return (copied, skipped);
        }

        /// <summary>
        /// Changes one occurrence of a shift (the one on <paramref name="originalDate"/>): its day, times,
        /// and whether it repeats every week. For recurring shifts, <paramref name="scope"/> decides whether
        /// other weeks change too.
        /// </summary>
        public async Task<Result> UpdateOccurrenceAsync(int employeeId, int shiftId, DateOnly originalDate,
            DateOnly newDate, TimeOnly newStart, TimeOnly newEnd, bool isRecurring,
            ChangeScope scope = ChangeScope.ThisWeekOnly)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Shift shift = await FindAsync(db, employeeId, shiftId);
            if (shift == null)
            {
                return Result.Fail("That shift could not be found.");
            }

            Result check = await ValidateAsync(employeeId, newDate, newStart, newEnd, ignore: (shiftId, originalDate));
            if (!check.Success)
            {
                return check;
            }

            bool isFirstWeek = originalDate <= shift.Date;

            if (!shift.IsRecurring || (isFirstWeek && (!isRecurring || scope == ChangeScope.ThisAndFollowingWeeks)))
            {
                // A one-off (maybe being switched to recurring), or a recurring shift changed from its
                // very first week: just change the shift itself
                shift.Date = newDate;
                shift.StartTime = newStart;
                shift.EndTime = newEnd;
                shift.IsRecurring = isRecurring;
                if (!isRecurring)
                {
                    shift.RepeatUntil = null;
                }
            }
            else if (!isRecurring)
            {
                // Stop repeating: keep earlier weeks, make this week a one-off, drop future weeks
                shift.RepeatUntil = originalDate.AddDays(-1);
                db.Shifts.Add(new Shift
                {
                    EmployeeId = employeeId, Date = newDate, StartTime = newStart, EndTime = newEnd
                });
            }
            else if (scope == ChangeScope.ThisWeekOnly)
            {
                // Hide the recurring shift this week and put a one-off in its place
                shift.Skips.Add(new ShiftSkip { Date = originalDate });
                db.Shifts.Add(new Shift
                {
                    EmployeeId = employeeId, Date = newDate, StartTime = newStart, EndTime = newEnd
                });
            }
            else
            {
                // End the old series last week, and start a new series from this week with the new times
                db.Shifts.Add(new Shift
                {
                    EmployeeId = employeeId, Date = newDate, StartTime = newStart, EndTime = newEnd,
                    IsRecurring = true, RepeatUntil = shift.RepeatUntil
                });
                shift.RepeatUntil = originalDate.AddDays(-1);
            }

            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// Removes the shift on <paramref name="date"/>. For recurring shifts, <paramref name="scope"/>
        /// decides whether later weeks are removed too.
        /// </summary>
        public async Task<Result> DeleteOccurrenceAsync(int employeeId, int shiftId, DateOnly date,
            ChangeScope scope = ChangeScope.ThisWeekOnly)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Shift shift = await FindAsync(db, employeeId, shiftId);
            if (shift == null)
            {
                return Result.Fail("That shift could not be found.");
            }

            if (!shift.IsRecurring || (scope == ChangeScope.ThisAndFollowingWeeks && date <= shift.Date))
            {
                db.Shifts.Remove(shift);
            }
            else if (scope == ChangeScope.ThisWeekOnly)
            {
                shift.Skips.Add(new ShiftSkip { Date = date });
            }
            else
            {
                shift.RepeatUntil = date.AddDays(-1);
            }

            await db.SaveChangesAsync();
            return Result.Ok();
        }

        // ---------- helpers ----------

        private static Task<Shift> FindAsync(IApplicationDbContext db, int employeeId, int shiftId) =>
            db.Shifts.Include(s => s.Skips).FirstOrDefaultAsync(s => s.Id == shiftId && s.EmployeeId == employeeId);

        /// <summary>
        /// Checks the times make sense and don't overlap anything else on that day.
        /// <paramref name="ignore"/> is the occurrence being moved, so it doesn't clash with itself.
        /// </summary>
        private async Task<Result> ValidateAsync(int employeeId, DateOnly date, TimeOnly start, TimeOnly end,
            (int ShiftId, DateOnly Date)? ignore)
        {
            if (end <= start)
            {
                return Result.Fail("End time must be after the start time.");
            }

            List<ShiftOccurrence> week = await GetWeekAsync(employeeId, WeekStartOf(date));
            bool overlaps = week
                .Where(o => o.Date == date)
                .Where(o => ignore == null || o.ShiftId != ignore.Value.ShiftId || o.Date != ignore.Value.Date)
                // Two blocks overlap if each one starts before the other ends
                .Any(o => start < o.EndTime && o.StartTime < end);

            return overlaps ? Result.Fail("That overlaps with hours you already have on that day.") : Result.Ok();
        }

        /// <summary>The date in the given week that falls on the same weekday as <paramref name="date"/>.</summary>
        private static DateOnly SameWeekdayInWeek(DateOnly date, DateOnly weekStart) =>
            weekStart.AddDays(((int)date.DayOfWeek + 6) % 7);

        private static bool RecursOn(Shift shift, DateOnly date) =>
            date >= shift.Date &&
            (shift.RepeatUntil == null || date <= shift.RepeatUntil) &&
            shift.Skips.All(k => k.Date != date);
    }
}
