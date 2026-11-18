using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Removing someone (they go to the archive) and adding them back with a clean slate.</summary>
    public class ArchiveTests : IDisposable
    {
        private static readonly DateOnly Today = new(2026, 11, 18); // a Wednesday

        private readonly TestDatabase _test = new();
        private readonly EmployeeService _employees;
        private readonly ScheduleService _schedule;
        private readonly MeetingService _meetings;

        public ArchiveTests()
        {
            _employees = new EmployeeService(_test.Factory);
            _schedule = new ScheduleService(_test.Factory);
            _meetings = new MeetingService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private static TimeOnly T(int hour) => new(hour, 0);

        [Fact]
        public async Task Removing_someone_records_when_and_adding_back_clears_it()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");

            await _employees.UpdateAsync(alex, isBoss: false, isActive: false);
            Employee removed = await _test.Db.Employees.SingleAsync(e => e.Id == alex.Id);
            Assert.False(removed.IsActive);
            Assert.NotNull(removed.RemovedOn);

            await _employees.ReturnAsync(_test.Group.Id, alex.UserId, "Alex", isBoss: false, Today);
            Employee back = await _test.Db.Employees.SingleAsync(e => e.Id == alex.Id);
            Assert.True(back.IsActive);
            Assert.Null(back.RemovedOn);
        }

        [Fact]
        public async Task Coming_back_keeps_past_hours_but_not_upcoming_ones()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex", isActive: false);
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(-14), T(9), T(12), isRecurring: false); // in the past
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(-21), T(13), T(17), isRecurring: true); // weekly, started before
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(1), T(9), T(17), isRecurring: false);   // upcoming one-off
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(5), T(8), T(10), isRecurring: true);    // weekly, starts later

            await _employees.ReturnAsync(_test.Group.Id, alex.UserId, "Alex Smith", isBoss: true, Today);

            var shifts = await _test.Db.Shifts.Where(s => s.EmployeeId == alex.Id).OrderBy(s => s.Date).ToListAsync();
            Assert.Equal(2, shifts.Count);
            Assert.Equal(Today.AddDays(-21), shifts[0].Date);
            Assert.Equal(Today.AddDays(-1), shifts[0].RepeatUntil); // weekly block stops before today
            Assert.Equal(Today.AddDays(-14), shifts[1].Date);       // past one-off kept for Reports

            Employee back = await _test.Db.Employees.SingleAsync(e => e.Id == alex.Id);
            Assert.Equal("Alex Smith", back.Name);
            Assert.True(back.IsBoss);
        }

        [Fact]
        public async Task Coming_back_takes_them_off_upcoming_meetings_only()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex", isActive: false);
            Employee sam = await _test.AddEmployeeAsync("Sam");
            await _meetings.CreateAsync(_test.Group.Id,
                new MeetingInput("Last week", "", "", MeetingType.Meeting, Today.AddDays(-7), T(10), T(11), [alex.Id, sam.Id]));
            await _meetings.CreateAsync(_test.Group.Id,
                new MeetingInput("Next week", "", "", MeetingType.Meeting, Today.AddDays(7), T(10), T(11), [alex.Id, sam.Id]));

            await _employees.ReturnAsync(_test.Group.Id, alex.UserId, "Alex", isBoss: false, Today);

            var alexMeetings = await _test.Db.MeetingAttendees.Where(a => a.EmployeeId == alex.Id)
                .Select(a => a.Meeting.Title).ToListAsync();
            Assert.Equal(new[] { "Last week" }, alexMeetings);
            Assert.Equal(2, await _test.Db.MeetingAttendees.CountAsync(a => a.EmployeeId == sam.Id));
        }

        [Fact]
        public async Task Someone_new_to_the_group_is_just_added()
        {
            Employee added = await _employees.ReturnAsync(_test.Group.Id, "new-user", "Jo", isBoss: false, Today);

            Employee stored = await _test.Db.Employees.SingleAsync(e => e.Id == added.Id);
            Assert.Equal("Jo", stored.Name);
            Assert.True(stored.IsActive);
        }
    }
}
