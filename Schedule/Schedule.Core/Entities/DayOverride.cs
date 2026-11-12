using System;
using System.Collections.Generic;
using Byui.Schedule.Core.Entities.Common;

namespace Byui.Schedule.Core.Entities
{
    /// <summary>
    /// "This specific date is different from my normal pattern."
    /// Its <see cref="Blocks"/> replace the default shifts for that date. No blocks = day off.
    /// </summary>
    public class DayOverride : AuditableEntity
    {
        public int Id { get; set; }

        public int EmployeeId { get; set; }
        public Employee Employee { get; set; }

        public DateOnly Date { get; set; }

        /// <summary>Optional reason, e.g. "Dentist" or "Thanksgiving".</summary>
        public string Note { get; set; }

        public List<DayOverrideBlock> Blocks { get; set; } = new();
    }
}
