using System;
using System.Collections.Generic;
using Schedule.Core.Services;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Working out when the whole team is in at once.</summary>
    public class TogetherTests
    {
        private static readonly DateOnly Mon = new(2026, 11, 23);
        private static readonly DateOnly Tue = Mon.AddDays(1);

        private static ShiftOccurrence Shift(int person, DateOnly day, int startHour, int endHour, int startMinute = 0) =>
            new(0, person, day, new TimeOnly(startHour, startMinute), new TimeOnly(endHour, 0), false);

        [Fact]
        public void Finds_the_time_everyone_overlaps()
        {
            List<TogetherTime> times = Together.EveryoneIn([
                Shift(1, Mon, 9, 13),
                Shift(2, Mon, 11, 17),
                Shift(3, Mon, 10, 15)
            ]);

            TogetherTime only = Assert.Single(times);
            Assert.Equal(new TogetherTime(Mon, new TimeOnly(11, 0), new TimeOnly(13, 0)), only);
        }

        [Fact]
        public void A_day_someone_isnt_in_has_no_together_time()
        {
            // Person 2 works Tuesday only, so Monday isn't "everyone"
            List<TogetherTime> times = Together.EveryoneIn([
                Shift(1, Mon, 9, 17),
                Shift(1, Tue, 9, 17),
                Shift(2, Tue, 12, 14)
            ]);

            TogetherTime only = Assert.Single(times);
            Assert.Equal(Tue, only.Date);
        }

        [Fact]
        public void Split_hours_give_more_than_one_together_time()
        {
            List<TogetherTime> times = Together.EveryoneIn([
                Shift(1, Mon, 9, 12),
                Shift(1, Mon, 13, 17),
                Shift(2, Mon, 8, 17)
            ]);

            Assert.Equal(2, times.Count);
            Assert.Equal(new TimeOnly(9, 0), times[0].Start);
            Assert.Equal(new TimeOnly(13, 0), times[1].Start);
        }

        [Fact]
        public void Back_to_back_blocks_count_as_one()
        {
            List<TogetherTime> times = Together.EveryoneIn([
                Shift(1, Mon, 9, 11),
                Shift(1, Mon, 11, 13),
                Shift(2, Mon, 10, 12)
            ]);

            Assert.Equal(new TogetherTime(Mon, new TimeOnly(10, 0), new TimeOnly(12, 0)), Assert.Single(times));
        }

        [Fact]
        public void Overlaps_shorter_than_half_an_hour_and_teams_of_one_are_left_out()
        {
            Assert.Empty(Together.EveryoneIn([Shift(1, Mon, 9, 12), Shift(2, Mon, 11, 12, startMinute: 45)]));
            Assert.Empty(Together.EveryoneIn([Shift(1, Mon, 9, 17)]));
        }
    }
}
