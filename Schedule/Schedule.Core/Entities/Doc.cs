using System.Collections.Generic;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A document in the group's Docs: an HTML page the team keeps for reference. It gets there by itself when the card it
    /// was made on is approved as finished (then it's "approved"), or someone adds it straight to Docs. Each change is
    /// kept as a <see cref="DocVersion"/>, newest shown. Anyone can change or remove documents that aren't approved;
    /// approved ones only supervisors can.
    /// </summary>
    public class Doc : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        public string Title { get; set; }

        /// <summary>The project it's filed under on the Docs page, if any.</summary>
        public int? ProjectId { get; set; }
        public TaskProject Project { get; set; }

        /// <summary>The card it came from, if any (cleared if the card is deleted; the document stays).</summary>
        public int? TaskCardId { get; set; }
        public TaskCard TaskCard { get; set; }

        /// <summary>The file name it had on the card, to recognise new versions when the card is approved again.</summary>
        public string SourceFileName { get; set; }

        /// <summary>Came from a card a supervisor approved as finished.</summary>
        public bool IsApproved { get; set; }

        public List<DocVersion> Versions { get; set; } = new();
    }

    /// <summary>One version of a document: the page itself, with its pictures already put in, so it always shows them.</summary>
    public class DocVersion : AuditableEntity
    {
        public int Id { get; set; }

        public int DocId { get; set; }
        public Doc Doc { get; set; }

        /// <summary>1 for the first version, then 2, 3...</summary>
        public int Number { get; set; }

        public string FileName { get; set; }

        public byte[] Data { get; set; }

        /// <summary>Came from a card approved as finished (rather than added straight to Docs).</summary>
        public bool FromApprovedCard { get; set; }
    }
}
