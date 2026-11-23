using System;
using Schedule.Core.Entities.Common;

namespace Schedule.Core.Entities
{
    /// <summary>What a notification is about (sets its icon).</summary>
    public enum NotificationKind
    {
        Mention,
        Comment,
        Assigned,
        NeedsApproval,
        Approved,
        ReadyForReview,
        SentBack,
        Finished,
        MeetingInvite,
        SpiritualThought
    }

    /// <summary>
    /// Something someone did that another person should know about, shown under the bell in the header.
    /// Who did it and when are recorded automatically (<see cref="AuditableEntity.CreatedByName"/>), and nobody is ever
    /// notified about their own actions.
    /// </summary>
    public class Notification : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }

        /// <summary>Who it's for.</summary>
        public int EmployeeId { get; set; }
        public Employee Employee { get; set; }

        /// <summary>Their sign-in account, so their own actions can be left out.</summary>
        public string RecipientUserId { get; set; }

        public NotificationKind Kind { get; set; }

        /// <summary>What happened, after the person's name: "commented on “Fix the login page”".</summary>
        public string Text { get; set; }

        /// <summary>A short quote, e.g. the start of the comment. Optional.</summary>
        public string Detail { get; set; }

        /// <summary>Where clicking it goes, e.g. "tasks?card=12".</summary>
        public string Link { get; set; }

        /// <summary>When they opened or cleared it (null while it's new).</summary>
        public DateTimeOffset? ReadOn { get; set; }
    }
}
