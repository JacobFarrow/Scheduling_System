using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Entities;

namespace Schedule.Core.Services
{
    /// <summary>One person's line in the hours report.</summary>
    public class PersonHours
    {
        public Employee Employee { get; init; }

        /// <summary>Hours per week, keyed by that week's Monday. Only days inside the report's range count.</summary>
        public Dictionary<DateOnly, double> HoursByWeek { get; init; } = new();

        public double Total => HoursByWeek.Values.Sum();
    }

    /// <summary>Everything the Reports page (and the Excel download) shows for a date range.</summary>
    public class HoursReport
    {
        public DateOnly From { get; init; }
        public DateOnly To { get; init; }

        /// <summary>The Monday of every week the range touches, oldest first.</summary>
        public List<DateOnly> Weeks { get; init; } = new();

        public List<PersonHours> People { get; init; } = new();

        /// <summary>Every block of hours in the range (for the detailed sheet in the download).</summary>
        public List<ShiftOccurrence> Shifts { get; init; } = new();

        public List<Meeting> Meetings { get; init; } = new();

        public double TotalHours => People.Sum(p => p.Total);
    }

    /// <summary>
    /// Builds the "look back" hours report for bosses.
    /// </summary>
    public class ReportService
    {
        private readonly EmployeeService _employees;
        private readonly ScheduleService _schedule;
        private readonly MeetingService _meetings;

        public ReportService(EmployeeService employees, ScheduleService schedule, MeetingService meetings)
        {
            _employees = employees;
            _schedule = schedule;
            _meetings = meetings;
        }

        /// <summary>
        /// A group's hours and meetings between <paramref name="from"/> and <paramref name="to"/> (both included).
        /// Pass <paramref name="employeeId"/> to report on one person; leave it empty for everyone.
        /// </summary>
        public async Task<HoursReport> GetAsync(int groupId, DateOnly from, DateOnly to, int? employeeId)
        {
            if (to < from)
            {
                (from, to) = (to, from);
            }

            List<ShiftOccurrence> shifts = await _schedule.GetRangeAsync(groupId, employeeId, from, to);
            List<Meeting> meetings = await _meetings.GetRangeAsync(groupId, from, to, employeeId);
            List<Employee> staff = await _employees.GetAllStaffAsync(groupId);

            var weeks = new List<DateOnly>();
            for (DateOnly w = ScheduleService.WeekStartOf(from); w <= to; w = w.AddDays(7))
            {
                weeks.Add(w);
            }

            // Show the chosen person, or everyone still on the team plus anyone who has left but had hours then
            var peopleWithHours = shifts.Select(s => s.EmployeeId).ToHashSet();
            IEnumerable<Employee> people = employeeId != null
                ? staff.Where(e => e.Id == employeeId)
                : staff.Where(e => e.IsActive || peopleWithHours.Contains(e.Id));

            List<PersonHours> rows = people
                .Select(e => new PersonHours
                {
                    Employee = e,
                    HoursByWeek = weeks.ToDictionary(
                        w => w,
                        w => shifts
                            .Where(s => s.EmployeeId == e.Id && ScheduleService.WeekStartOf(s.Date) == w)
                            .Sum(s => s.Hours))
                })
                .OrderBy(r => r.Employee.Name)
                .ToList();

            return new HoursReport
            {
                From = from,
                To = to,
                Weeks = weeks,
                People = rows,
                Shifts = shifts,
                Meetings = meetings
            };
        }
    }
}
