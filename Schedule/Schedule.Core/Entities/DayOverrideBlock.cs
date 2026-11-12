using System;
using Byui.Schedule.Core.Entities.Common;

namespace Byui.Schedule.Core.Entities
{
    /// <summary>
    /// One block of hours on a changed date (see <see cref="DayOverride"/>).
    /// </summary>
    public class DayOverrideBlock : AuditableEntity
    {
        public int Id { get; set; }

        public int DayOverrideId { get; set; }
        public DayOverride DayOverride { get; set; }

        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }

        public double Hours => (EndTime - StartTime).TotalHours;
    }
}
