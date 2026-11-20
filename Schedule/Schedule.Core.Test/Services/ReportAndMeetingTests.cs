using System;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>The hours report and the meeting rules.</summary>
    public class ReportAndMeetingTests : IDisposable
    {
        private static readonly DateOnly Week1 = new(2026, 11, 9);
        private static readonly DateOnly Week2 = Week1.AddDays(7);

        private readonly TestDatabase _test = new();
        private readonly ScheduleService _schedule;
        private readonly MeetingService _meetings;
        private readonly ReportService _reports;

        public ReportAndMeetingTests()
        {
            var employees = new EmployeeService(_test.Factory);
            _schedule = new ScheduleService(_test.Factory);
            _meetings = new MeetingService(_test.Factory);
            _reports = new ReportService(employees, _schedule, _meetings, new DayReportService(_test.Factory), new UnitTestClock());
        }

        public void Dispose() => _test.Dispose();

        private static TimeOnly T(int hour) => new(hour, 0);

        private static MeetingInput Meeting(string title, DateOnly date, params int[] attendeeIds) =>
            new(title, "", "", MeetingType.Meeting, date, T(10), T(11), attendeeIds);

        // ---------- reports ----------

        [Fact]
        public async Task Report_totals_each_persons_hours_per_week()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Employee sam = await _test.AddEmployeeAsync("Sam");
            await _schedule.AddShiftAsync(alex.Id, Week1, T(9), T(12), isRecurring: true);   // 3 h every week
            await _schedule.AddShiftAsync(alex.Id, Week2.AddDays(2), T(13), T(17), isRecurring: false); // +4 h in week 2
            await _schedule.AddShiftAsync(sam.Id, Week2, T(8), T(10), isRecurring: false);   // 2 h in week 2

            HoursReport report = await _reports.GetAsync(_test.Group.Id, Week1, Week2.AddDays(6), employeeId: null);

            Assert.Equal(new[] { Week1, Week2 }, report.Weeks);
            PersonHours alexRow = report.People.Single(p => p.Employee.Id == alex.Id);
            Assert.Equal(3, alexRow.HoursByWeek[Week1]);
            Assert.Equal(7, alexRow.HoursByWeek[Week2]);
            Assert.Equal(10, alexRow.Total);
            Assert.Equal(12, report.TotalHours);
        }

        [Fact]
        public async Task Report_includes_supervisors_and_keeps_people_who_left_if_they_had_hours()
        {
            Employee boss = await _test.AddEmployeeAsync("Boss", isBoss: true);
            Employee gone = await _test.AddEmployeeAsync("Gone", isActive: false);
            await _test.AddEmployeeAsync("Gone, no hours", isActive: false);
            await _schedule.AddShiftAsync(gone.Id, Week1, T(9), T(12), isRecurring: false);
            await _schedule.AddShiftAsync(boss.Id, Week1, T(13), T(15), isRecurring: false);

            HoursReport report = await _reports.GetAsync(_test.Group.Id, Week1, Week1.AddDays(6), employeeId: null);

            Assert.Equal(new[] { "Boss", "Gone" }, report.People.Select(p => p.Employee.Name));
            Assert.Equal(5, report.TotalHours);
        }

        // ---------- meetings anyone can add ----------

        [Fact]
        public async Task You_see_meetings_you_created_even_if_you_are_not_invited()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Employee priya = await _test.AddEmployeeAsync("Priya");
            await _meetings.CreateAsync(_test.Group.Id, Meeting("For Priya", Week1, priya.Id)); // created by the test user

            Assert.Empty(await _meetings.GetWeekAsync(_test.Group.Id, Week1, alex.Id));
            Assert.Single(await _meetings.GetWeekAsync(_test.Group.Id, Week1, alex.Id, orCreatedBy: "unit-test-user"));
            Assert.Empty(await _meetings.GetWeekAsync(_test.Group.Id, Week1, alex.Id, orCreatedBy: "someone-else"));
        }

        [Fact]
        public async Task Only_the_creator_or_a_supervisor_can_change_a_meeting()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            MeetingInput input = Meeting("Planning", Week1, alex.Id);
            await _meetings.CreateAsync(_test.Group.Id, input); // created by "unit-test-user"
            Meeting meeting = Assert.Single(await _meetings.GetWeekAsync(_test.Group.Id, Week1, null));

            // Someone else who isn't a supervisor can't change or delete it
            Assert.False((await _meetings.UpdateAsync(_test.Group.Id, meeting.Id, input with { Title = "Hijacked" }, onlyIfCreatedBy: "someone-else")).Success);
            Assert.False((await _meetings.DeleteAsync(_test.Group.Id, meeting.Id, onlyIfCreatedBy: "someone-else")).Success);

            // The creator can
            Assert.True((await _meetings.UpdateAsync(_test.Group.Id, meeting.Id, input with { Title = "Renamed" }, onlyIfCreatedBy: "unit-test-user")).Success);
            Assert.Equal("Renamed", Assert.Single(await _meetings.GetWeekAsync(_test.Group.Id, Week1, null)).Title);

            // A supervisor (no restriction) can
            Assert.True((await _meetings.DeleteAsync(_test.Group.Id, meeting.Id)).Success);
            Assert.Empty(await _meetings.GetWeekAsync(_test.Group.Id, Week1, null));
        }

        [Fact]
        public async Task Report_only_counts_days_inside_the_chosen_dates()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Week1, T(9), T(12), isRecurring: false);          // Monday
            await _schedule.AddShiftAsync(alex.Id, Week1.AddDays(4), T(9), T(12), isRecurring: false); // Friday

            // Only Wednesday to Sunday
            HoursReport report = await _reports.GetAsync(_test.Group.Id, Week1.AddDays(2), Week1.AddDays(6), employeeId: null);

            Assert.Equal(3, report.TotalHours);
        }

        // ---------- meetings ----------

        [Fact]
        public async Task People_only_see_meetings_they_are_invited_to()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Employee sam = await _test.AddEmployeeAsync("Sam");
            await _meetings.CreateAsync(_test.Group.Id, Meeting("Everyone", Week1, alex.Id, sam.Id));
            await _meetings.CreateAsync(_test.Group.Id, Meeting("Just Alex", Week1.AddDays(1), alex.Id));

            Assert.Equal(2, (await _meetings.GetWeekAsync(_test.Group.Id, Week1, alex.Id)).Count);
            Assert.Equal("Everyone", Assert.Single(await _meetings.GetWeekAsync(_test.Group.Id, Week1, sam.Id)).Title);
            Assert.Equal(2, (await _meetings.GetWeekAsync(_test.Group.Id, Week1, attendeeId: null)).Count); // bosses see all
        }

        [Fact]
        public async Task A_meeting_needs_a_title_valid_times_and_someone_invited()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");

            Assert.False((await _meetings.CreateAsync(_test.Group.Id, Meeting("", Week1, alex.Id))).Success);
            Assert.False((await _meetings.CreateAsync(_test.Group.Id, Meeting("No one", Week1))).Success);
            Assert.False((await _meetings.CreateAsync(_test.Group.Id, 
                new MeetingInput("Backwards", "", "", MeetingType.Meeting, Week1, T(11), T(10), new[] { alex.Id }))).Success);
        }

        [Fact]
        public async Task Editing_a_meeting_can_swap_who_is_invited()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Employee sam = await _test.AddEmployeeAsync("Sam");
            Employee priya = await _test.AddEmployeeAsync("Priya");
            await _meetings.CreateAsync(_test.Group.Id, Meeting("Check-in", Week1, alex.Id, priya.Id));
            Meeting meeting = Assert.Single(await _meetings.GetWeekAsync(_test.Group.Id, Week1, null));

            Result result = await _meetings.UpdateAsync(_test.Group.Id, meeting.Id, Meeting("Check-in", Week1, sam.Id, priya.Id));

            Assert.True(result.Success);
            Meeting updated = Assert.Single(await _meetings.GetWeekAsync(_test.Group.Id, Week1, null));
            Assert.Equal(new[] { priya.Id, sam.Id }.OrderBy(i => i), updated.Attendees.Select(a => a.EmployeeId).OrderBy(i => i));
        }

        [Fact]
        public async Task Deleting_a_meeting_also_removes_its_invite_list()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _meetings.CreateAsync(_test.Group.Id, Meeting("Check-in", Week1, alex.Id));
            Meeting meeting = Assert.Single(await _meetings.GetWeekAsync(_test.Group.Id, Week1, null));

            await _meetings.DeleteAsync(_test.Group.Id, meeting.Id);

            Assert.Empty(await _meetings.GetWeekAsync(_test.Group.Id, Week1, null));
            Assert.Empty(_test.Db.MeetingAttendees);
        }
    }
}
