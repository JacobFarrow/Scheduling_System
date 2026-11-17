using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>
    /// The rules for working hours: one-off vs repeating blocks, changing "this week only" vs
    /// "this and following weeks", overlaps, and copying last week.
    /// </summary>
    public class ScheduleServiceTests : IDisposable
    {
        // Four Mondays in a row to test with
        private static readonly DateOnly Week1 = new(2026, 11, 9);
        private static readonly DateOnly Week2 = Week1.AddDays(7);
        private static readonly DateOnly Week3 = Week1.AddDays(14);
        private static readonly DateOnly Week4 = Week1.AddDays(21);

        private readonly TestDatabase _test = new();
        private readonly ScheduleService _schedule;

        public ScheduleServiceTests()
        {
            _schedule = new ScheduleService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private static TimeOnly T(int hour, int minute = 0) => new(hour, minute);

        private static DateOnly Tuesday(DateOnly monday) => monday.AddDays(1);
        private static DateOnly Wednesday(DateOnly monday) => monday.AddDays(2);

        // ---------- week start ----------

        [Theory]
        [InlineData("2026-11-09", "2026-11-09")] // Monday stays Monday
        [InlineData("2026-11-12", "2026-11-09")] // Thursday -> that week's Monday
        [InlineData("2026-11-15", "2026-11-09")] // Sunday belongs to the week before
        public void WeekStartOf_returns_the_Monday(string date, string expected)
        {
            Assert.Equal(DateOnly.Parse(expected), ScheduleService.WeekStartOf(DateOnly.Parse(date)));
        }

        // ---------- adding ----------

        [Fact]
        public async Task One_off_hours_only_show_in_their_own_week()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Result added = await _schedule.AddShiftAsync(alex.Id, Tuesday(Week1), T(9), T(12), isRecurring: false);

            Assert.True(added.Success);
            Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week1));
            Assert.Empty(await _schedule.GetWeekAsync(alex.Id, Week2));
        }

        [Fact]
        public async Task Repeating_hours_show_every_week_from_when_they_start()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Tuesday(Week2), T(9), T(12), isRecurring: true);

            Assert.Empty(await _schedule.GetWeekAsync(alex.Id, Week1)); // before it started

            foreach (DateOnly week in new[] { Week2, Week3, Week4 })
            {
                ShiftOccurrence o = Assert.Single(await _schedule.GetWeekAsync(alex.Id, week));
                Assert.Equal(Tuesday(week), o.Date);
                Assert.True(o.IsRecurring);
            }
        }

        [Fact]
        public async Task End_time_must_be_after_start_time()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Result result = await _schedule.AddShiftAsync(alex.Id, Week1, T(12), T(9), isRecurring: false);

            Assert.False(result.Success);
            Assert.Empty(await _schedule.GetWeekAsync(alex.Id, Week1));
        }

        [Fact]
        public async Task Overlapping_hours_on_the_same_day_are_refused()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Week1, T(9), T(12), isRecurring: false);

            Result overlap = await _schedule.AddShiftAsync(alex.Id, Week1, T(11), T(14), isRecurring: false);
            Result touching = await _schedule.AddShiftAsync(alex.Id, Week1, T(12), T(15), isRecurring: false);

            Assert.False(overlap.Success);
            Assert.True(touching.Success); // starting exactly when the other ends is fine
        }

        [Fact]
        public async Task A_one_off_cannot_overlap_a_repeating_block_in_that_week()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Week1, T(8), T(12), isRecurring: true);

            Result result = await _schedule.AddShiftAsync(alex.Id, Week3, T(10), T(11), isRecurring: false);

            Assert.False(result.Success);
        }

        [Fact]
        public async Task Different_people_can_work_the_same_hours()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Employee sam = await _test.AddEmployeeAsync("Sam");

            await _schedule.AddShiftAsync(alex.Id, Week1, T(9), T(12), isRecurring: false);
            Result result = await _schedule.AddShiftAsync(sam.Id, Week1, T(9), T(12), isRecurring: false);

            Assert.True(result.Success);
        }

        // ---------- changing a repeating block ----------

        [Fact]
        public async Task Moving_a_repeating_block_for_this_week_only_leaves_other_weeks_alone()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Tuesday(Week1), T(9), T(17), isRecurring: true);
            ShiftOccurrence week2 = Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week2));

            // Move week 2's Tuesday to Wednesday
            Result result = await _schedule.UpdateOccurrenceAsync(alex.Id, week2.ShiftId, week2.Date,
                Wednesday(Week2), T(9), T(17), isRecurring: true, ChangeScope.ThisWeekOnly);

            Assert.True(result.Success);

            ShiftOccurrence moved = Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week2));
            Assert.Equal(Wednesday(Week2), moved.Date);
            Assert.False(moved.IsRecurring); // it's now a one-off for that week

            Assert.Equal(Tuesday(Week1), Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week1)).Date);
            Assert.Equal(Tuesday(Week3), Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week3)).Date);
        }

        [Fact]
        public async Task Changing_this_and_following_weeks_keeps_earlier_weeks_as_they_were()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Tuesday(Week1), T(9), T(17), isRecurring: true);
            ShiftOccurrence week3 = Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week3));

            // From week 3 on, work 10-2 instead
            await _schedule.UpdateOccurrenceAsync(alex.Id, week3.ShiftId, week3.Date,
                week3.Date, T(10), T(14), isRecurring: true, ChangeScope.ThisAndFollowingWeeks);

            Assert.Equal(T(9), Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week1)).StartTime);
            Assert.Equal(T(9), Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week2)).StartTime);
            Assert.Equal(T(10), Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week3)).StartTime);
            Assert.Equal(T(10), Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week4)).StartTime);
        }

        [Fact]
        public async Task Turning_repeat_off_keeps_past_weeks_and_this_week_but_drops_future_weeks()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Tuesday(Week1), T(9), T(17), isRecurring: true);
            ShiftOccurrence week3 = Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week3));

            await _schedule.UpdateOccurrenceAsync(alex.Id, week3.ShiftId, week3.Date,
                week3.Date, week3.StartTime, week3.EndTime, isRecurring: false);

            Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week1));
            Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week2));
            Assert.False(Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week3)).IsRecurring);
            Assert.Empty(await _schedule.GetWeekAsync(alex.Id, Week4));
        }

        [Fact]
        public async Task Turning_a_one_off_into_a_repeating_block_fills_later_weeks()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Tuesday(Week1), T(9), T(12), isRecurring: false);
            ShiftOccurrence block = Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week1));

            await _schedule.UpdateOccurrenceAsync(alex.Id, block.ShiftId, block.Date,
                block.Date, block.StartTime, block.EndTime, isRecurring: true);

            Assert.True(Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week4)).IsRecurring);
        }

        // ---------- deleting ----------

        [Fact]
        public async Task Deleting_a_repeating_block_for_this_week_only_skips_just_that_week()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Tuesday(Week1), T(9), T(17), isRecurring: true);
            ShiftOccurrence week2 = Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week2));

            await _schedule.DeleteOccurrenceAsync(alex.Id, week2.ShiftId, week2.Date, ChangeScope.ThisWeekOnly);

            Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week1));
            Assert.Empty(await _schedule.GetWeekAsync(alex.Id, Week2));
            Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week3));
        }

        [Fact]
        public async Task Deleting_this_and_following_weeks_ends_the_repeat()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Tuesday(Week1), T(9), T(17), isRecurring: true);
            ShiftOccurrence week3 = Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week3));

            await _schedule.DeleteOccurrenceAsync(alex.Id, week3.ShiftId, week3.Date, ChangeScope.ThisAndFollowingWeeks);

            Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week2));
            Assert.Empty(await _schedule.GetWeekAsync(alex.Id, Week3));
            Assert.Empty(await _schedule.GetWeekAsync(alex.Id, Week4));
        }

        [Fact]
        public async Task People_cannot_change_someone_elses_hours()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Employee sam = await _test.AddEmployeeAsync("Sam");
            await _schedule.AddShiftAsync(alex.Id, Week1, T(9), T(12), isRecurring: false);
            ShiftOccurrence alexs = Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week1));

            Result result = await _schedule.DeleteOccurrenceAsync(sam.Id, alexs.ShiftId, alexs.Date);

            Assert.False(result.Success);
            Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week1));
        }

        // ---------- looking at more than one week / person ----------

        [Fact]
        public async Task A_date_range_includes_each_repeat_once_per_week()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Tuesday(Week1), T(9), T(12), isRecurring: true);

            List<ShiftOccurrence> range = await _schedule.GetRangeAsync(_test.Group.Id, alex.Id, Week1, Week3.AddDays(6));

            Assert.Equal(3, range.Count);
            Assert.Equal(9, range.Sum(o => o.Hours));
        }

        [Fact]
        public async Task The_team_week_includes_supervisors_but_not_people_who_have_left()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Employee boss = await _test.AddEmployeeAsync("Boss", isBoss: true);
            Employee gone = await _test.AddEmployeeAsync("Gone", isActive: false);
            foreach (Employee e in new[] { alex, boss, gone })
            {
                await _schedule.AddShiftAsync(e.Id, Week1, T(9), T(12), isRecurring: false);
            }

            var who = (await _schedule.GetTeamWeekAsync(_test.Group.Id, Week1)).Select(s => s.EmployeeId).OrderBy(id => id);
            Assert.Equal(new[] { alex.Id, boss.Id }.OrderBy(id => id), who);
        }

        [Fact]
        public async Task Availability_says_who_is_working_partly_working_or_not_scheduled()
        {
            Employee full = await _test.AddEmployeeAsync("Full");
            Employee split = await _test.AddEmployeeAsync("Split");   // two blocks that join up
            Employee part = await _test.AddEmployeeAsync("Part");
            Employee off = await _test.AddEmployeeAsync("Off");
            await _schedule.AddShiftAsync(full.Id, Week1, T(9), T(17), isRecurring: false);
            await _schedule.AddShiftAsync(split.Id, Week1, T(9), T(10, 30), isRecurring: false);
            await _schedule.AddShiftAsync(split.Id, Week1, T(10, 30), T(12), isRecurring: false);
            await _schedule.AddShiftAsync(part.Id, Week1, T(10, 30), T(17), isRecurring: false);
            await _schedule.AddShiftAsync(off.Id, Tuesday(Week1), T(9), T(17), isRecurring: false);

            Dictionary<int, Availability> who = await _schedule.GetAvailabilityAsync(_test.Group.Id, Week1, T(10), T(11));

            Assert.Equal(Availability.Working, who[full.Id]);
            Assert.Equal(Availability.Working, who[split.Id]);
            Assert.Equal(Availability.Partly, who[part.Id]);
            Assert.False(who.ContainsKey(off.Id)); // nothing that day = not scheduled
        }

        // ---------- copy last week ----------

        [Fact]
        public async Task Copy_last_week_copies_one_off_hours_to_the_same_weekdays()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Week1, T(8), T(12), isRecurring: false);
            await _schedule.AddShiftAsync(alex.Id, Wednesday(Week1), T(13), T(17), isRecurring: false);

            var (copied, skipped) = await _schedule.CopyPreviousWeekAsync(alex.Id, Week2);

            Assert.Equal(2, copied);
            Assert.Equal(0, skipped);
            List<ShiftOccurrence> week2 = await _schedule.GetWeekAsync(alex.Id, Week2);
            Assert.Equal(new[] { Week2, Wednesday(Week2) }, week2.Select(o => o.Date));
            Assert.All(week2, o => Assert.False(o.IsRecurring));
        }

        [Fact]
        public async Task Copy_last_week_leaves_out_repeating_hours_so_they_are_not_doubled()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Week1, T(8), T(12), isRecurring: true);

            var (copied, _) = await _schedule.CopyPreviousWeekAsync(alex.Id, Week2);

            Assert.Equal(0, copied);
            Assert.Single(await _schedule.GetWeekAsync(alex.Id, Week2)); // just the repeating one
        }

        [Fact]
        public async Task Copy_last_week_skips_blocks_that_would_overlap_hours_already_there()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Week1, T(8), T(12), isRecurring: false);
            await _schedule.AddShiftAsync(alex.Id, Tuesday(Week1), T(8), T(12), isRecurring: false);
            await _schedule.AddShiftAsync(alex.Id, Week2, T(10), T(14), isRecurring: false); // clashes with Monday

            var (copied, skipped) = await _schedule.CopyPreviousWeekAsync(alex.Id, Week2);

            Assert.Equal(1, copied);
            Assert.Equal(1, skipped);
            Assert.Equal(2, (await _schedule.GetWeekAsync(alex.Id, Week2)).Count);
        }
    }
}
