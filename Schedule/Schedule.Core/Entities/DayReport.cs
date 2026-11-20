using System;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// What someone did on a day they worked: the list they used to send to the group chat at the end of the day.
    /// One per person per day. Only they and the supervisors can read it.
    /// </summary>
    public class DayReport : AuditableEntity
    {
        public int Id { get; set; }

        public int EmployeeId { get; set; }
        public Employee Employee { get; set; }

        /// <summary>The day it's about.</summary>
        public DateOnly Date { get; set; }

        /// <summary>The things they did, one per line.</summary>
        public string Text { get; set; }

        /// <summary>When it was first sent (in the team's time zone). Changing it later doesn't change this.</summary>
        public DateTimeOffset SubmittedOn { get; set; }

        /// <summary>The Tasks cards they worked on that day (optional).</summary>
        public System.Collections.Generic.List<DayReportCard> Cards { get; set; } = new();
    }
}

namespace Schedule.Core.Entities
{
    /// <summary>"On this day, they worked on this card." Links a day report to a card on the Tasks board.</summary>
    public class DayReportCard
    {
        public int DayReportId { get; set; }
        public DayReport DayReport { get; set; }

        public int TaskCardId { get; set; }
        public TaskCard TaskCard { get; set; }
    }
}
