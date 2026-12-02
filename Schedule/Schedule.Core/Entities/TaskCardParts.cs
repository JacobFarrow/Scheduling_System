using System;
using System.Collections.Generic;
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

        /// <summary>
        /// A supervisor's comment, kept in the card's own "Supervisor comments" section so it's easy to find (for example
        /// why the story isn't approved yet). Only supervisors can write these.
        /// </summary>
        public bool IsSupervisorNote { get; set; }

        /// <summary>Shown under "Supervisor comments": a supervisor's comment, or their note when sending work back.</summary>
        public bool IsFromSupervisor => IsSupervisorNote || IsSendBack;

        /// <summary>Pictures and files added with the comment.</summary>
        public List<TaskAttachment> Attachments { get; set; } = new();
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

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A picture (like a screenshot) or a link added to a card. Pictures are shrunk in the browser first and kept in the
    /// database; links are just an address and a name. Who added it and when are recorded automatically.
    /// </summary>
    public class TaskAttachment : AuditableEntity
    {
        public int Id { get; set; }

        public int TaskCardId { get; set; }
        public TaskCard TaskCard { get; set; }

        /// <summary>The comment it was added with, or null when it was added to the card itself.</summary>
        public int? TaskCommentId { get; set; }
        public TaskComment TaskComment { get; set; }

        /// <summary>The picture's file name, or the name shown for a link.</summary>
        public string Name { get; set; }

        /// <summary>The web address, for a link (null for a picture).</summary>
        public string Url { get; set; }

        /// <summary>The picture itself (null for a link).</summary>
        public byte[] Data { get; set; }

        /// <summary>For a picture or file: its type, e.g. "image/png" or "application/pdf".</summary>
        public string ContentType { get; set; }

        /// <summary>A picture (shown on the card), rather than a file to download or a link.</summary>
        public bool IsImage => Url == null && ContentType != null && ContentType.StartsWith("image/");

        /// <summary>A web page document (HTML, with its own CSS and JavaScript) that can be viewed in the app.</summary>
        public bool IsDocument => Url == null && ContentType == "text/html";

        /// <summary>A link to a web page.</summary>
        public bool IsLink => Url != null;
    }
}
