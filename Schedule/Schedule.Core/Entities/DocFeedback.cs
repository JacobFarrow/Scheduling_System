using System;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A piece of feedback on a file in Docs: about the whole file, or about a part of it someone highlighted (the
    /// highlighted words, with a little of the text either side so the right place is found again). Anyone in the group
    /// can tick it off as done, or reopen it; done feedback stays in the file's history.
    /// </summary>
    public class DocFeedback : AuditableEntity
    {
        public int Id { get; set; }

        public int DocId { get; set; }
        public Doc Doc { get; set; }

        /// <summary>The version that was showing when it was written.</summary>
        public int VersionNumber { get; set; }

        public string Text { get; set; }

        /// <summary>The highlighted words, or null for feedback on the whole file.</summary>
        public string Quote { get; set; }

        /// <summary>A little of the text just before the highlighted words, to find the right spot if the words show up more than once.</summary>
        public string QuotePrefix { get; set; }

        /// <summary>A little of the text just after the highlighted words.</summary>
        public string QuoteSuffix { get; set; }

        /// <summary>The colour picked for the highlight or drawing (one of DocService.FeedbackColors; null: the first, yellow).</summary>
        public string Color { get; set; }

        /// <summary>
        /// Lines drawn on the page with the pen or highlighter, as JSON: the page width they were drawn at ("w") and the
        /// strokes, each with its colour ("c"), width ("s"), whether it's a see-through highlighter ("h") and its points
        /// ("p", x and y in turn). Null when nothing was drawn.
        /// </summary>
        public string Drawing { get; set; }

        public bool IsDone { get; set; }
        public DateTimeOffset? DoneOn { get; set; }
        public string DoneById { get; set; }
        public string DoneByName { get; set; }
    }
}
