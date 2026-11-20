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
    /// <summary>
    /// Groups: join codes, and making sure each group only ever sees its own people, hours, meetings and reports.
    /// </summary>
    public class GroupTests : IDisposable
    {
        private static readonly DateOnly Week1 = new(2026, 11, 9);

        private readonly TestDatabase _test = new();
        private readonly GroupService _groups;
        private readonly EmployeeService _employees;
        private readonly ScheduleService _schedule;
        private readonly MeetingService _meetings;
        private readonly ReportService _reports;

        public GroupTests()
        {
            _groups = new GroupService(_test.Factory);
            _employees = new EmployeeService(_test.Factory);
            _schedule = new ScheduleService(_test.Factory);
            _meetings = new MeetingService(_test.Factory);
            _reports = new ReportService(_employees, _schedule, _meetings, new DayReportService(_test.Factory), new UnitTestClock());
        }

        public void Dispose() => _test.Dispose();

        private static TimeOnly T(int hour) => new(hour, 0);

        // ---------- join codes ----------

        [Fact]
        public async Task A_new_group_gets_a_readable_join_code()
        {
            (Result result, Group group) = await _groups.CreateAsync("Front Desk");

            Assert.True(result.Success);
            Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}$", group.JoinCode);
            Assert.DoesNotContain('O', group.JoinCode); // no look-alike letters
            Assert.DoesNotContain('0', group.JoinCode);
        }

        [Fact]
        public async Task A_group_needs_a_name()
        {
            (Result result, _) = await _groups.CreateAsync("  ");
            Assert.False(result.Success);
        }

        [Theory]
        [InlineData(false)] // typed exactly
        [InlineData(true)]  // typed loosely: lowercase, no dash, spaces
        public async Task Groups_can_be_found_by_their_code(bool typedLoosely)
        {
            (_, Group group) = await _groups.CreateAsync("Front Desk");
            string typed = typedLoosely ? $"  {group.JoinCode.Replace("-", "").ToLowerInvariant()} " : group.JoinCode;

            Group found = await _groups.FindByCodeAsync(typed);

            Assert.Equal(group.Id, found?.Id);
        }

        [Fact]
        public async Task A_new_code_replaces_the_old_one()
        {
            (_, Group group) = await _groups.CreateAsync("Front Desk");
            string oldCode = group.JoinCode;

            string newCode = await _groups.RegenerateCodeAsync(group.Id);

            Assert.NotEqual(oldCode, newCode);
            Assert.Null(await _groups.FindByCodeAsync(oldCode));
            Assert.Equal(group.Id, (await _groups.FindByCodeAsync(newCode))?.Id);
        }

        [Fact]
        public async Task Wrong_codes_find_nothing()
        {
            Assert.Null(await _groups.FindByCodeAsync("ZZZZ-ZZZZ"));
            Assert.Null(await _groups.FindByCodeAsync(""));
        }

        // ---------- keeping groups apart ----------

        [Fact]
        public async Task The_team_week_only_shows_your_own_group()
        {
            Group other = await _test.AddGroupAsync("Library");
            Employee mine = await _test.AddEmployeeAsync("Alex");
            Employee theirs = await _test.AddEmployeeAsync("Jamie", group: other);
            await _schedule.AddShiftAsync(mine.Id, Week1, T(9), T(12), isRecurring: false);
            await _schedule.AddShiftAsync(theirs.Id, Week1, T(9), T(12), isRecurring: false);

            Assert.Equal(mine.Id, Assert.Single(await _schedule.GetTeamWeekAsync(_test.Group.Id, Week1)).EmployeeId);
            Assert.Equal(theirs.Id, Assert.Single(await _schedule.GetTeamWeekAsync(other.Id, Week1)).EmployeeId);
            Assert.Equal(new[] { "Alex" }, (await _employees.GetTeamAsync(_test.Group.Id)).Select(e => e.Name));
        }

        [Fact]
        public async Task Meetings_and_reports_only_show_your_own_group()
        {
            Group other = await _test.AddGroupAsync("Library");
            Employee mine = await _test.AddEmployeeAsync("Alex");
            Employee theirs = await _test.AddEmployeeAsync("Jamie", group: other);
            await _schedule.AddShiftAsync(theirs.Id, Week1, T(9), T(17), isRecurring: false);
            await _meetings.CreateAsync(other.Id,
                new MeetingInput("Their meeting", "", "", MeetingType.Meeting, Week1, T(10), T(11), new[] { theirs.Id }));

            Assert.Empty(await _meetings.GetWeekAsync(_test.Group.Id, Week1, attendeeId: null));
            HoursReport report = await _reports.GetAsync(_test.Group.Id, Week1, Week1.AddDays(6), employeeId: null);
            Assert.Equal(new[] { "Alex" }, report.People.Select(p => p.Employee.Name));
            Assert.Equal(0, report.TotalHours);
        }

        [Fact]
        public async Task You_cannot_invite_people_from_another_group()
        {
            Group other = await _test.AddGroupAsync("Library");
            Employee theirs = await _test.AddEmployeeAsync("Jamie", group: other);

            Result result = await _meetings.CreateAsync(_test.Group.Id,
                new MeetingInput("Sneaky", "", "", MeetingType.Meeting, Week1, T(10), T(11), new[] { theirs.Id }));

            Assert.False(result.Success);
        }

        [Fact]
        public async Task You_cannot_edit_or_delete_another_groups_meeting()
        {
            Group other = await _test.AddGroupAsync("Library");
            Employee theirs = await _test.AddEmployeeAsync("Jamie", group: other);
            var input = new MeetingInput("Theirs", "", "", MeetingType.Meeting, Week1, T(10), T(11), new[] { theirs.Id });
            await _meetings.CreateAsync(other.Id, input);
            Meeting meeting = Assert.Single(await _meetings.GetWeekAsync(other.Id, Week1, null));

            Assert.False((await _meetings.UpdateAsync(_test.Group.Id, meeting.Id, input with { Title = "Changed" })).Success);
            Assert.False((await _meetings.DeleteAsync(_test.Group.Id, meeting.Id)).Success);
            Assert.Equal("Theirs", Assert.Single(await _meetings.GetWeekAsync(other.Id, Week1, null)).Title);
        }

        [Fact]
        public async Task A_supervisor_can_be_in_several_groups()
        {
            Group other = await _test.AddGroupAsync("Library");
            string userId = Guid.NewGuid().ToString();
            await _employees.CreateAsync(_test.Group.Id, userId, "Windy", isBoss: true);
            await _employees.CreateAsync(other.Id, userId, "Windy", isBoss: true);

            Assert.Equal(2, (await _employees.GetMembershipsAsync(userId)).Count);
            Assert.Equal(new[] { "Library", "Test group" }, (await _groups.GetForUserAsync(userId)).Select(g => g.Name));
        }

        [Fact]
        public async Task Deleting_a_group_removes_everything_in_it_and_nothing_else()
        {
            Group doomed = await _test.AddGroupAsync("Old team");
            Employee goner = await _test.AddEmployeeAsync("Gone", group: doomed);
            Employee keeper = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(goner.Id, Week1, T(9), T(12), isRecurring: true);
            await _schedule.AddShiftAsync(keeper.Id, Week1, T(9), T(12), isRecurring: true);
            ShiftOccurrence repeat = Assert.Single(await _schedule.GetWeekAsync(goner.Id, Week1.AddDays(7)));
            await _schedule.DeleteOccurrenceAsync(goner.Id, repeat.ShiftId, repeat.Date); // creates a "skip" row too
            var input = new MeetingInput("Meeting", "", "", MeetingType.Meeting, Week1, T(10), T(11), new[] { goner.Id });
            await _meetings.CreateAsync(doomed.Id, input);
            await _meetings.CreateAsync(_test.Group.Id, input with { AttendeeIds = new[] { keeper.Id } });

            System.Collections.Generic.List<string> members = await _groups.DeleteAsync(doomed.Id);

            Assert.Equal(new[] { goner.UserId }, members);
            Assert.Null(await _groups.GetAsync(doomed.Id));
            Assert.DoesNotContain(_test.Db.Employees, e => e.GroupId == doomed.Id);
            Assert.DoesNotContain(_test.Db.Shifts, s => s.EmployeeId == goner.Id);
            Assert.Empty(_test.Db.ShiftSkips);
            Assert.DoesNotContain(_test.Db.Meetings, m => m.GroupId == doomed.Id);

            // The other group is untouched
            Assert.Single(await _schedule.GetWeekAsync(keeper.Id, Week1));
            Assert.Single(await _meetings.GetWeekAsync(_test.Group.Id, Week1, null));
        }

        [Fact]
        public async Task A_profile_colour_and_photo_apply_in_every_group()
        {
            Group other = await _test.AddGroupAsync("Library");
            string userId = Guid.NewGuid().ToString();
            await _employees.CreateAsync(_test.Group.Id, userId, "Windy", isBoss: true);
            await _employees.CreateAsync(other.Id, userId, "Windy", isBoss: true);
            Employee someoneElse = await _test.AddEmployeeAsync("Alex");

            await _employees.UpdateLookAsync(userId, "#EC4899", "v1");

            Assert.All(await _employees.GetMembershipsAsync(userId), m =>
            {
                Assert.Equal("#EC4899", m.Color);
                Assert.Equal("v1", m.PhotoVersion);
            });
            Assert.Null((await _employees.GetAsync(_test.Group.Id, someoneElse.Id)).Color);
        }

        [Fact]
        public async Task Looking_up_someone_from_another_group_finds_nothing()
        {
            Group other = await _test.AddGroupAsync("Library");
            Employee theirs = await _test.AddEmployeeAsync("Jamie", group: other);

            Assert.Null(await _employees.GetAsync(_test.Group.Id, theirs.Id));
            Assert.NotNull(await _employees.GetAsync(other.Id, theirs.Id));
        }
    }
}
