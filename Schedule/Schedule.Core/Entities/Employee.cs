using System.Collections.Generic;
using Byui.Schedule.Core.Entities.Common;

namespace Byui.Schedule.Core.Entities
{
    /// <summary>
    /// A person on the team. Created automatically the first time they sign in.
    /// </summary>
    public class Employee : AuditableEntity
    {
        public int Id { get; set; }

        /// <summary>
        /// The BYU-I I-Number from their login. Used to match the signed-in user to this row.
        /// </summary>
        public string INumber { get; set; }

        public string Name { get; set; }

        /// <summary>
        /// Set to false when someone leaves, instead of deleting them (keeps their history).
        /// </summary>
        public bool IsActive { get; set; } = true;

        public List<DefaultShift> DefaultShifts { get; set; } = new();
        public List<DayOverride> DayOverrides { get; set; } = new();
        public List<MeetingAttendee> Meetings { get; set; } = new();
    }
}
