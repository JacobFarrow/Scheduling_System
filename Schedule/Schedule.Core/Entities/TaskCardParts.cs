using System;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>One step on a card's checklist, ticked off when it's done.</summary>
    public class TaskChecklistItem : AuditableEntity
    {
        public int Id { get; set; }

        public int TaskCardId { get; set; }
        public TaskCard TaskCard { get; set; }

        public string Text { get; set; }

        public bool IsDone { get; set; }

        /// <summary>Who ticked it, and when (empty while it isn't done).</summary>
        public string DoneByName { get; set; }
        public DateTimeOffset? DoneOn { get; set; }

        /// <summary>Its place on the list, top to bottom.</summary>
        public int Position { get; set; }
    }

    /// <summary>A comment on a card. Who wrote it and when are recorded automatically.</summary>
    public class TaskComment : AuditableEntity
    {
        public int Id { get; set; }

        public int TaskCardId { get; set; }
        public TaskCard TaskCard { get; set; }

        public string Text { get; set; }

        /// <summary>A supervisor's note when they sent the card back from Review (shown highlighted).</summary>
        public bool IsSendBack { get; set; }
    }

    /// <summary>
    /// One line in a card's history, like "Moved from This sprint to Work in progress".
    /// Who did it and when are recorded automatically.
    /// </summary>
    public class TaskEvent : AuditableEntity
    {
        public int Id { get; set; }

        public int TaskCardId { get; set; }
        public TaskCard TaskCard { get; set; }

        public string Text { get; set; }
    }
}
