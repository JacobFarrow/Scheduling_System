using System.Collections.Generic;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A project on the Tasks board: a name and a colour that related cards share, so they can be folded into one stack
    /// in each column. Cards in a project still move between columns on their own. Anyone can make one; whoever made it
    /// and supervisors can rename or delete it (its cards stay, just without the project).
    /// </summary>
    public class TaskProject : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        public string Name { get; set; }

        /// <summary>A colour like "#7c3aed", for its stacks on the board.</summary>
        public string Color { get; set; }

        public List<TaskCard> Cards { get; set; } = new();
    }
}
