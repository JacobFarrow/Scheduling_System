using System.Collections.Generic;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A file in the group's Docs. Files added to a card arrive by themselves, in a folder for the card (inside its
    /// project's folder), and become "approved" when the card is approved as finished; anyone can also add files straight
    /// to Docs. Each change is kept as a <see cref="DocVersion"/>, newest shown. Anyone can change or remove files that
    /// aren't approved; approved ones only supervisors can.
    /// </summary>
    public class Doc : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        public string Title { get; set; }

        /// <summary>The folder it's in, or null for the top of Docs.</summary>
        public int? FolderId { get; set; }
        public DocFolder Folder { get; set; }

        /// <summary>The card it came from, if any (cleared if the card is deleted and the file was approved).</summary>
        public int? TaskCardId { get; set; }
        public TaskCard TaskCard { get; set; }

        /// <summary>The file's name on the card, to recognise new versions of it.</summary>
        public string SourceFileName { get; set; }

        /// <summary>Its card was approved as finished by a supervisor (since this version was added).</summary>
        public bool IsApproved { get; set; }

        public List<DocVersion> Versions { get; set; } = new();
    }

    /// <summary>One version of a file in Docs.</summary>
    public class DocVersion : AuditableEntity
    {
        public int Id { get; set; }

        public int DocId { get; set; }
        public Doc Doc { get; set; }

        /// <summary>1 for the first version, then 2, 3...</summary>
        public int Number { get; set; }

        public string FileName { get; set; }

        public byte[] Data { get; set; }

        /// <summary>The version that was there when its card was approved as finished.</summary>
        public bool FromApprovedCard { get; set; }

        /// <summary>The card file it was copied from, if any (just the number: the card file can be removed later).</summary>
        public int? TaskAttachmentId { get; set; }
    }

    /// <summary>
    /// A folder in Docs. People make their own (inside each other too); the app makes one for each project and each
    /// card when a file is first added to the card, and a "Pictures" folder inside a card's folder for its pictures.
    /// </summary>
    public class DocFolder : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        /// <summary>Its name (project and card folders show the project's or card's current name instead).</summary>
        public string Name { get; set; }

        /// <summary>The folder it's in, or null for the top of Docs.</summary>
        public int? ParentId { get; set; }
        public DocFolder Parent { get; set; }

        /// <summary>The project it was made for, if any.</summary>
        public int? ProjectId { get; set; }
        public TaskProject Project { get; set; }

        /// <summary>The card it was made for, if any (its own folder, or the "Pictures" folder inside it).</summary>
        public int? TaskCardId { get; set; }
        public TaskCard TaskCard { get; set; }

        /// <summary>The "Pictures" folder inside a card's folder.</summary>
        public bool IsPictures { get; set; }
    }
}
