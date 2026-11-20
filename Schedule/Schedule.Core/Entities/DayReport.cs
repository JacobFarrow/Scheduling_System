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
    }
}
