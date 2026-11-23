using System.Collections.Generic;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A team that uses the app (e.g. "Front Desk"). Each group's people, hours, meetings and reports are
    /// private to that group. Supervisors join a group with its <see cref="JoinCode"/>.
    /// </summary>
    public class Group : AuditableEntity
    {
        public int Id { get; set; }

        public string Name { get; set; }

        /// <summary>
        /// The code a supervisor types to join this group, e.g. "K7QF-2M9P". Supervisors can replace it at any time.
        /// </summary>
        public string JoinCode { get; set; }

        /// <summary>Show US public holidays (New Year's Day, Thanksgiving...) on the group's calendars.</summary>
        public bool ShowPublicHolidays { get; set; } = true;

        public List<Employee> Members { get; set; } = new();
        public List<Meeting> Meetings { get; set; } = new();
    }
}
