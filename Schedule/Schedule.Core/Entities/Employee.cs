using System.Collections.Generic;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A person in a group. A coworker has exactly one of these. A supervisor has one for each group they belong to
    /// (all linked to the same sign-in account by <see cref="UserId"/>).
    /// </summary>
    public class Employee : AuditableEntity
    {
        public int Id { get; set; }

        /// <summary>The group this person belongs to.</summary>
        public int GroupId { get; set; }
        public Group Group { get; set; }

        /// <summary>
        /// The id of their sign-in account. Used to match whoever is signed in to this row.
        /// </summary>
        public string UserId { get; set; }

        public string Name { get; set; }

        /// <summary>
        /// False when someone has left the group, instead of deleting them and losing history.
        /// </summary>
        public bool IsActive { get; set; } = true;

        /// <summary>
        /// Supervisors manage people and meetings and view reports, but don't have a schedule of their own,
        /// so they're left off the team calendar, invite lists and reports.
        /// </summary>
        public bool IsBoss { get; set; }

        public List<Shift> Shifts { get; set; } = new();
        public List<MeetingAttendee> Meetings { get; set; } = new();
    }
}
