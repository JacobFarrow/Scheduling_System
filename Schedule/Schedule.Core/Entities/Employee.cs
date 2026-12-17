using System;
using System.Collections.Generic;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A person in a group. An employee has exactly one of these. A supervisor has one for each group they belong to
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

        /// <summary>When they were removed from the group (shown in the People page's archive). Empty while they're in it.</summary>
        public DateTimeOffset? RemovedOn { get; set; }

        /// <summary>
        /// Supervisors also manage people, see every meeting and view reports. Everyone (supervisors included)
        /// can add their own hours and create meetings.
        /// </summary>
        public bool IsBoss { get; set; }

        /// <summary>
        /// The colour they picked on their profile (like "#0EA5E9"), or null to get one automatically.
        /// Kept the same in all of a person's groups.
        /// </summary>
        public string Color { get; set; }

        /// <summary>
        /// Changes every time they upload a new profile photo (null when they don't have one).
        /// The photo itself is stored on their sign-in account; this just tells pages whether to show it.
        /// </summary>
        public string PhotoVersion { get; set; }

        /// <summary>
        /// Their birthday (month 1-12 and day), shown on everyone's calendars. Optional, and no year is kept.
        /// Kept the same in all of a person's groups.
        /// </summary>
        public int? BirthMonth { get; set; }
        public int? BirthDay { get; set; }

        /// <summary>The team they're in within the group (see <see cref="WorkTeam"/>), or null for none.</summary>
        public int? TeamId { get; set; }
        public WorkTeam Team { get; set; }

        public List<Shift> Shifts { get; set; } = new();
        public List<MeetingAttendee> Meetings { get; set; } = new();
    }
}
