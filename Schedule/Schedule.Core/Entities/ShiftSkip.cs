using System;

namespace Byui.Schedule.Core.Entities
{
    /// <summary>
    /// "Don't show this recurring shift on this date." Created when someone removes or changes
    /// a recurring shift for just one week.
    /// </summary>
    public class ShiftSkip
    {
        public int Id { get; set; }

        public int ShiftId { get; set; }
        public Shift Shift { get; set; }

        public DateOnly Date { get; set; }
    }
}
