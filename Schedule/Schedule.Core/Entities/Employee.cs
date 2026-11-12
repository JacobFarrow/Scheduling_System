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

        /// <summary>
        /// Bosses manage meetings and view reports but don't have a schedule of their own,
        /// so they're left off the team calendar and the meeting invite list.
        /// Kept in step with their login role each time they visit.
        /// </summary>
        public bool IsBoss { get; set; }

        public List<Shift> Shifts { get; set; } = new();
        public List<MeetingAttendee> Meetings { get; set; } = new();
    }
}
