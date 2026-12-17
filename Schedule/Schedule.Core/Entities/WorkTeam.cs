using System.Collections.Generic;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A smaller team inside a group (e.g. "Night crew"), shown as "Team" in the app. Supervisors make them on the
    /// People page and put people in them; each person is in one team or none. Deleting a team just leaves its people
    /// without a team.
    /// </summary>
    public class WorkTeam : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        public string Name { get; set; }

        /// <summary>A colour like "#0d9488", for its label.</summary>
        public string Color { get; set; }

        public List<Employee> Members { get; set; } = new();
    }
}
