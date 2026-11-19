using System;
using Schedule.Core.Entities.Common;
using Schedule.Core.Entities.Enums;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A short message a supervisor posts for the whole group, like "Office closed Friday" or "Training on the 3rd".
    /// It shows as a banner at the top of every page from <see cref="StartsOn"/> to <see cref="EndsOn"/>.
    /// </summary>
    public class Announcement : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        public string Message { get; set; }

        /// <summary>Sets the banner's colour and icon.</summary>
        public AnnouncementKind Kind { get; set; } = AnnouncementKind.Info;

        /// <summary>The first day the banner shows.</summary>
        public DateOnly StartsOn { get; set; }

        /// <summary>The last day the banner shows (it disappears by itself after this).</summary>
        public DateOnly EndsOn { get; set; }
    }
}
