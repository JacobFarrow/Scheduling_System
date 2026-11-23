using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Holidays, the group's own important days, and birthdays on the calendar.</summary>
    public class HolidayTests : IDisposable
    {
        private readonly TestDatabase _test = new();
        private readonly HolidayService _holidays;
        private readonly EmployeeService _employees;

        public HolidayTests()
        {
            _holidays = new HolidayService(_test.Factory);
            _employees = new EmployeeService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        [Theory]
        [InlineData(2026, "Thanksgiving", 11, 26)]
        [InlineData(2027, "Thanksgiving", 11, 25)]
        [InlineData(2026, "Memorial Day", 5, 25)]
        [InlineData(2026, "Labor Day", 9, 7)]
        [InlineData(2026, "Martin Luther King Jr. Day", 1, 19)]
        [InlineData(2026, "Presidents' Day", 2, 16)]
        [InlineData(2026, "Christmas Day", 12, 25)]
        public void Us_public_holidays_land_on_the_right_day(int year, string name, int month, int day)
        {
            SpecialDay holiday = HolidayService.UsPublicHolidays(year).Single(h => h.Name == name);
            Assert.Equal(new DateOnly(year, month, day), holiday.Date);
            Assert.True(holiday.IsPublicHoliday);
        }

        [Fact]
        public async Task The_calendar_shows_public_holidays_and_the_group_s_own_days()
        {
            await _holidays.AddAsync(_test.Group.Id, "Team lunch", new DateOnly(2026, 11, 27));

            var days = await _holidays.GetAsync(_test.Group.Id, new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 29));

            Assert.Equal(new[] { "Thanksgiving", "Team lunch" }, days.Select(d => d.Name));
            Assert.False(days[1].IsPublicHoliday);
        }

        [Fact]
        public async Task Public_holidays_can_be_turned_off()
        {
            await _holidays.SetShowPublicAsync(_test.Group.Id, false);

            Assert.False(await _holidays.GetShowPublicAsync(_test.Group.Id));
            Assert.Empty(await _holidays.GetAsync(_test.Group.Id, new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 29)));
        }

        [Fact]
        public async Task A_holiday_needs_a_name_and_can_be_deleted()
        {
            Assert.False((await _holidays.AddAsync(_test.Group.Id, "  ", new DateOnly(2026, 12, 1))).Success);

            await _holidays.AddAsync(_test.Group.Id, "Office party", new DateOnly(2026, 12, 18));
            Holiday added = Assert.Single(await _holidays.GetCustomAsync(_test.Group.Id, new DateOnly(2026, 1, 1)));
            await _holidays.DeleteAsync(_test.Group.Id, added.Id);

            Assert.Empty(await _test.Db.Holidays.ToListAsync());
        }

        [Fact]
        public async Task Another_group_s_days_are_not_shown()
        {
            Group other = await _test.AddGroupAsync("Other");
            await _holidays.AddAsync(other.Id, "Their party", new DateOnly(2026, 12, 18));
            await _holidays.SetShowPublicAsync(_test.Group.Id, false);

            Assert.Empty(await _holidays.GetAsync(_test.Group.Id, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));
        }

        // ---------- birthdays ----------

        [Fact]
        public async Task A_birthday_is_set_in_all_of_someone_s_groups()
        {
            Group other = await _test.AddGroupAsync("Other");
            Employee here = await _test.AddEmployeeAsync("Windy", isBoss: true);
            Employee there = await _test.AddEmployeeAsync("Windy", isBoss: true, group: other);
            there.UserId = here.UserId;
            _test.Db.Update(there);
            await _test.Db.SaveChangesAsync();

            Assert.True((await _employees.SetBirthdayAsync(here.UserId, 3, 14)).Success);

            Assert.All(await _test.Db.Employees.Where(e => e.UserId == here.UserId).ToListAsync(), e =>
            {
                Assert.Equal(3, e.BirthMonth);
                Assert.Equal(14, e.BirthDay);
            });
        }

        [Theory]
        [InlineData(2, 30)]
        [InlineData(13, 1)]
        [InlineData(4, 31)]
        public async Task Impossible_birthdays_are_refused(int month, int day)
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Assert.False((await _employees.SetBirthdayAsync(alex.UserId, month, day)).Success);
        }

        [Fact]
        public async Task A_birthday_can_be_removed()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _employees.SetBirthdayAsync(alex.UserId, 6, 1);
            await _employees.SetBirthdayAsync(alex.UserId, null, null);

            Assert.Null((await _test.Db.Employees.SingleAsync(e => e.Id == alex.Id)).BirthMonth);
        }

        [Fact]
        public void Birthdays_show_on_the_right_days_and_leap_day_moves_to_the_28th()
        {
            var people = new[]
            {
                new Employee { Name = "Alex", BirthMonth = 11, BirthDay = 25 },
                new Employee { Name = "Leap", BirthMonth = 2, BirthDay = 29 },
                new Employee { Name = "Nobody" }
            };

            var november = HolidayService.Birthdays(people, new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 29));
            Assert.Equal(new DateOnly(2026, 11, 25), Assert.Single(november).Date);

            var february = HolidayService.Birthdays(people, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));
            Assert.Equal(new DateOnly(2027, 2, 28), Assert.Single(february).Date);

            // Across New Year: the range spans two years
            var newYear = HolidayService.Birthdays(
                [new Employee { Name = "Jan", BirthMonth = 1, BirthDay = 2 }], new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 8));
            Assert.Equal(new DateOnly(2027, 1, 2), Assert.Single(newYear).Date);
        }
    }
}
