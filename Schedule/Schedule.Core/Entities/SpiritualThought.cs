using System;
using System.Collections.Generic;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// The spiritual thought shared at the week's meeting, with its invitation: something to try to do that week.
    /// One per group per week. Everyone can write back what they did about it (<see cref="Responses"/>).
    /// </summary>
    public class SpiritualThought : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        /// <summary>The Monday of the week it's for.</summary>
        public DateOnly WeekStart { get; set; }

        /// <summary>The thought itself, e.g. a scripture or a short message.</summary>
        public string Thought { get; set; }

        /// <summary>What everyone is invited to do this week. Optional.</summary>
        public string Invitation { get; set; }

        /// <summary>Who gave the thought at the meeting (or null if not said).</summary>
        public int? GivenById { get; set; }
        public Employee GivenBy { get; set; }

        public List<ThoughtResponse> Responses { get; set; } = new();
    }

    /// <summary>Someone's note on what they did about the week's invitation.</summary>
    public class ThoughtResponse : AuditableEntity
    {
        public int Id { get; set; }

        public int SpiritualThoughtId { get; set; }
        public SpiritualThought SpiritualThought { get; set; }

        public int EmployeeId { get; set; }
        public Employee Employee { get; set; }

        public string Text { get; set; }
    }
}
