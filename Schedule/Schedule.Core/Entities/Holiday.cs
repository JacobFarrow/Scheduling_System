using System;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// An important day a supervisor added for the group (a company event, a day the office is closed...).
    /// Shown on everyone's calendars, alongside the US public holidays.
    /// </summary>
    public class Holiday : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        public string Name { get; set; }

        public DateOnly Date { get; set; }
    }
}
