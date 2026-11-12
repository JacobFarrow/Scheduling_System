using System;
using Byui.Schedule.Core.Entities.Common;

namespace Byui.Schedule.Core.Entities
{
    /// <summary>
    /// One block of hours in an employee's normal weekly pattern.
    /// Several rows on the same day = a split shift.
    /// </summary>
    public class DefaultShift : AuditableEntity
    {
        public int Id { get; set; }

        public int EmployeeId { get; set; }
        public Employee Employee { get; set; }

        public DayOfWeek DayOfWeek { get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }

        public double Hours => (EndTime - StartTime).TotalHours;
    }
}
