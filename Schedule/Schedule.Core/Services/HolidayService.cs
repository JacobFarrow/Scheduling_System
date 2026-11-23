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
    /// <summary>A holiday or important day on the calendar.</summary>
    /// <param name="Id">The group's own day (can be deleted), or null for a US public holiday.</param>
    public record SpecialDay(DateOnly Date, string Name, int? Id = null)
    {
        public bool IsPublicHoliday => Id == null;
    }

    /// <summary>A birthday on the calendar (this year's date, so it lines up with the days shown).</summary>
    public record BirthdayOn(DateOnly Date, Employee Person);

    /// <summary>
    /// Holidays and important days for a group's calendars: the US public holidays (unless a supervisor turns them
    /// off) plus any days the group adds itself. Also works out whose birthday falls on which day.
    /// </summary>
    public class HolidayService
    {
        public const int MaxName = 100;

        private readonly IApplicationDbContextFactory _dbFactory;

        public HolidayService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>Every holiday and important day between <paramref name="from"/> and <paramref name="to"/>, in date order.</summary>
        public async Task<List<SpecialDay>> GetAsync(int groupId, DateOnly from, DateOnly to)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            bool showPublic = await db.Groups.Where(g => g.Id == groupId).Select(g => g.ShowPublicHolidays).FirstOrDefaultAsync();

            var days = new List<SpecialDay>();
            if (showPublic)
            {
                for (int year = from.Year; year <= to.Year; year++)
                {
                    days.AddRange(UsPublicHolidays(year).Where(d => d.Date >= from && d.Date <= to));
                }
            }

            days.AddRange(await db.Holidays
                .Where(h => h.GroupId == groupId && h.Date >= from && h.Date <= to)
                .Select(h => new SpecialDay(h.Date, h.Name, h.Id))
                .ToListAsync());

            return days.OrderBy(d => d.Date).ThenBy(d => d.Name).ToList();
        }

        /// <summary>The group's own days from <paramref name="from"/> on (for the list supervisors manage).</summary>
        public async Task<List<Holiday>> GetCustomAsync(int groupId, DateOnly from)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Holidays.AsNoTracking()
                .Where(h => h.GroupId == groupId && h.Date >= from)
                .OrderBy(h => h.Date)
                .ToListAsync();
        }

        public async Task<bool> GetShowPublicAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Groups.Where(g => g.Id == groupId).Select(g => g.ShowPublicHolidays).FirstOrDefaultAsync();
        }

        /// <summary>Turns the US public holidays on or off for the group.</summary>
        public async Task SetShowPublicAsync(int groupId, bool show)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Group group = await db.Groups.FirstOrDefaultAsync(g => g.Id == groupId);
            if (group != null)
            {
                group.ShowPublicHolidays = show;
                await db.SaveChangesAsync();
            }
        }

        public async Task<Result> AddAsync(int groupId, string name, DateOnly date)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0)
            {
                return Result.Fail("Give the day a name.");
            }
            if (name.Length > MaxName)
            {
                return Result.Fail($"Keep the name under {MaxName} characters.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            if (await db.Holidays.AnyAsync(h => h.GroupId == groupId && h.Date == date && h.Name == name))
            {
                return Result.Fail("That day is already on the list.");
            }

            db.Holidays.Add(new Holiday { GroupId = groupId, Name = name, Date = date });
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        public async Task<Result> DeleteAsync(int groupId, int holidayId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Holiday holiday = await db.Holidays.FirstOrDefaultAsync(h => h.Id == holidayId && h.GroupId == groupId);
            if (holiday != null)
            {
                db.Holidays.Remove(holiday);
                await db.SaveChangesAsync();
            }
            return Result.Ok();
        }

        // ---------- US public holidays ----------

        /// <summary>The US federal holidays in a year, on the day they fall (not moved for weekends).</summary>
        public static IEnumerable<SpecialDay> UsPublicHolidays(int year)
        {
            yield return new(new DateOnly(year, 1, 1), "New Year's Day");
            yield return new(Nth(year, 1, DayOfWeek.Monday, 3), "Martin Luther King Jr. Day");
            yield return new(Nth(year, 2, DayOfWeek.Monday, 3), "Presidents' Day");
            yield return new(Last(year, 5, DayOfWeek.Monday), "Memorial Day");
            yield return new(new DateOnly(year, 6, 19), "Juneteenth");
            yield return new(new DateOnly(year, 7, 4), "Independence Day");
            yield return new(Nth(year, 9, DayOfWeek.Monday, 1), "Labor Day");
            yield return new(Nth(year, 10, DayOfWeek.Monday, 2), "Columbus Day / Indigenous Peoples' Day");
            yield return new(new DateOnly(year, 11, 11), "Veterans Day");
            yield return new(Nth(year, 11, DayOfWeek.Thursday, 4), "Thanksgiving");
            yield return new(new DateOnly(year, 12, 25), "Christmas Day");
        }

        /// <summary>The nth weekday of a month (e.g. the 4th Thursday of November).</summary>
        private static DateOnly Nth(int year, int month, DayOfWeek day, int n)
        {
            var first = new DateOnly(year, month, 1);
            int offset = ((int)day - (int)first.DayOfWeek + 7) % 7;
            return first.AddDays(offset + 7 * (n - 1));
        }

        /// <summary>The last weekday of a month (e.g. the last Monday of May).</summary>
        private static DateOnly Last(int year, int month, DayOfWeek day)
        {
            var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
            int offset = ((int)last.DayOfWeek - (int)day + 7) % 7;
            return last.AddDays(-offset);
        }

        // ---------- birthdays ----------

        /// <summary>
        /// Whose birthday falls between <paramref name="from"/> and <paramref name="to"/>, in date order.
        /// Someone born on February 29 celebrates on the 28th in other years.
        /// </summary>
        public static List<BirthdayOn> Birthdays(IEnumerable<Employee> people, DateOnly from, DateOnly to)
        {
            var found = new List<BirthdayOn>();
            foreach (Employee p in people.Where(p => p.BirthMonth is >= 1 and <= 12 && p.BirthDay is >= 1))
            {
                for (int year = from.Year; year <= to.Year; year++)
                {
                    int day = Math.Min(p.BirthDay!.Value, DateTime.DaysInMonth(year, p.BirthMonth!.Value));
                    var date = new DateOnly(year, p.BirthMonth.Value, day);
                    if (date >= from && date <= to)
                    {
                        found.Add(new BirthdayOn(date, p));
                    }
                }
            }
            return found.OrderBy(b => b.Date).ThenBy(b => b.Person.Name).ToList();
        }

        /// <summary>Whether a month and day make a real birthday (February 29 is allowed).</summary>
        public static bool IsValidBirthday(int month, int day) =>
            month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2024, month);
    }
}
