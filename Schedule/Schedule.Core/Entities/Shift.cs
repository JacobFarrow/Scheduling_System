using System;
using System.Collections.Generic;
using Byui.Schedule.Core.Entities.Common;

namespace Byui.Schedule.Core.Entities
{
    /// <summary>
    /// A block of working hours.
    /// <para>
    /// Normally a one-off: it happens only on <see cref="Date"/>.
    /// If <see cref="IsRecurring"/> is on, it repeats every week on the same weekday, starting at <see cref="Date"/>
    /// and continuing until <see cref="RepeatUntil"/> (or forever if that's empty).
    /// </para>
    /// </summary>
    public class Shift : AuditableEntity
    {
        public int Id { get; set; }

        public int EmployeeId { get; set; }
        public Employee Employee { get; set; }

        /// <summary>The day of a one-off shift, or the first day of a recurring one.</summary>
        public DateOnly Date { get; set; }

        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }

        /// <summary>Repeat every week on the same weekday.</summary>
        public bool IsRecurring { get; set; }

        /// <summary>Last date a recurring shift happens (inclusive). Empty = repeats forever.</summary>
        public DateOnly? RepeatUntil { get; set; }

        /// <summary>Weeks where a recurring shift has been removed ("just this week").</summary>
        public List<ShiftSkip> Skips { get; set; } = new();
    }
}
