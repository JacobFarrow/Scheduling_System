using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule.Core.Services
{
    /// <summary>A stretch of time on one day when everyone is in at once.</summary>
    public record TogetherTime(DateOnly Date, TimeOnly Start, TimeOnly End)
    {
        public TimeSpan Length => End - Start;
    }

    /// <summary>
    /// Works out when the whole team is in at the same time (good for planning meetings or pairing).
    /// "Everyone" means everyone who has hours that week: people who haven't added any hours (or are away all week)
    /// don't stop the rest of the team from showing up as together.
    /// </summary>
    public static class Together
    {
        /// <summary>Shorter overlaps than this aren't worth showing.</summary>
        public static readonly TimeSpan MinLength = TimeSpan.FromMinutes(30);

        /// <summary>
        /// The times when everyone in <paramref name="shifts"/> is in at once, in date and time order.
        /// Pass the shifts of a whole week (or more), so someone with hours on other days still counts on this one.
        /// Needs at least two people.
        /// </summary>
        public static List<TogetherTime> EveryoneIn(IEnumerable<ShiftOccurrence> shifts)
        {
            List<ShiftOccurrence> all = shifts.ToList();
            List<int> people = all.Select(s => s.EmployeeId).Distinct().ToList();
            var found = new List<TogetherTime>();
            if (people.Count < 2)
            {
                return found;
            }

            foreach (IGrouping<DateOnly, ShiftOccurrence> day in all.GroupBy(s => s.Date).OrderBy(g => g.Key))
            {
                // Start with the first person's hours that day, then keep only the parts the next person is in too...
                List<(TimeOnly Start, TimeOnly End)> overlap = null;
                foreach (int person in people)
                {
                    List<(TimeOnly Start, TimeOnly End)> theirs = Merge(day.Where(s => s.EmployeeId == person));
                    overlap = overlap == null ? theirs : Intersect(overlap, theirs);
                    if (overlap.Count == 0)
                    {
                        break; // someone isn't in at the same time as the others
                    }
                }

                found.AddRange(overlap!
                    .Where(o => o.End - o.Start >= MinLength)
                    .Select(o => new TogetherTime(day.Key, o.Start, o.End)));
            }
            return found;
        }

        /// <summary>
        /// Like <see cref="EveryoneIn"/>, but each week on its own: "everyone" is whoever has hours in that week.
        /// </summary>
        public static List<TogetherTime> EveryoneInByWeek(IEnumerable<ShiftOccurrence> shifts) =>
            shifts.GroupBy(s => ScheduleService.WeekStartOf(s.Date))
                .OrderBy(w => w.Key)
                .SelectMany(EveryoneIn)
                .ToList();

        /// <summary>Someone's blocks of hours on one day, with overlapping or touching blocks joined up.</summary>
        private static List<(TimeOnly Start, TimeOnly End)> Merge(IEnumerable<ShiftOccurrence> shifts)
        {
            var merged = new List<(TimeOnly Start, TimeOnly End)>();
            foreach (ShiftOccurrence s in shifts.OrderBy(s => s.StartTime))
            {
                if (merged.Count > 0 && s.StartTime <= merged[^1].End)
                {
                    if (s.EndTime > merged[^1].End)
                    {
                        merged[^1] = (merged[^1].Start, s.EndTime);
                    }
                }
                else
                {
                    merged.Add((s.StartTime, s.EndTime));
                }
            }
            return merged;
        }

        /// <summary>The times that are in both lists.</summary>
        private static List<(TimeOnly Start, TimeOnly End)> Intersect(
            List<(TimeOnly Start, TimeOnly End)> a, List<(TimeOnly Start, TimeOnly End)> b)
        {
            var both = new List<(TimeOnly Start, TimeOnly End)>();
            int i = 0, j = 0;
            while (i < a.Count && j < b.Count)
            {
                TimeOnly start = a[i].Start > b[j].Start ? a[i].Start : b[j].Start;
                TimeOnly end = a[i].End < b[j].End ? a[i].End : b[j].End;
                if (start < end)
                {
                    both.Add((start, end));
                }
                // Move on from whichever block finishes first
                if (a[i].End < b[j].End)
                {
                    i++;
                }
                else
                {
                    j++;
                }
            }
            return both;
        }
    }
}
