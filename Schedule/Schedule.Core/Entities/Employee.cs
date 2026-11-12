using System.Collections.Generic;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A person in the app. Created when a boss adds them (or during first-time setup),
    /// together with their sign-in account.
    /// </summary>
    public class Employee : AuditableEntity
    {
        public int Id { get; set; }

        /// <summary>
        /// The id of their sign-in account. Used to match whoever is signed in to this row.
        /// </summary>
        public string UserId { get; set; }

        public string Name { get; set; }

        /// <summary>
        /// Set to false when someone leaves (their account is disabled), instead of deleting them and losing history.
        /// </summary>
        public bool IsActive { get; set; } = true;

        /// <summary>
        /// Bosses manage meetings and view reports but don't have a schedule of their own,
        /// so they're left off the team calendar, invite lists and reports.
        /// </summary>
        public bool IsBoss { get; set; }

        public List<Shift> Shifts { get; set; } = new();
        public List<MeetingAttendee> Meetings { get; set; } = new();
    }
}
