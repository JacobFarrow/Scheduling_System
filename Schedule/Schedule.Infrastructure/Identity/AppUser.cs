using Microsoft.AspNetCore.Identity;

namespace Schedule.Infrastructure.Identity
{
    /// <summary>
    /// A sign-in account (email + password), stored by ASP.NET Core Identity.
    /// The schedule data for the person lives on <see cref="Schedule.Core.Entities.Employee"/>, linked by user id.
    /// </summary>
    public class AppUser : IdentityUser
    {
        public string DisplayName { get; set; } = "";

        /// <summary>
        /// True after a boss creates the account or resets the password: the person must pick
        /// their own password the next time they sign in.
        /// </summary>
        public bool MustChangePassword { get; set; }

        /// <summary>
        /// The group the person is looking at right now. Only matters for supervisors in more than one group
        /// (they switch with the group menu in the header).
        /// </summary>
        public int? CurrentGroupId { get; set; }

        /// <summary>Their profile photo: a small JPEG (resized in the browser before upload), or null for none.</summary>
        public byte[] Photo { get; set; }

        /// <summary>How My Schedule opens: "Calendar", "List", or null for automatic (list on phones).</summary>
        public string MyScheduleView { get; set; }

        /// <summary>How the Team page opens: "Calendar", "Roster", "List", or null for automatic (list on phones).</summary>
        public string TeamView { get; set; }

        /// <summary>Light or dark: "Light", "Dark", or null to match their device.</summary>
        public string Theme { get; set; }

        /// <summary>True to hide the "who's in today" bubble in the corner of every page.</summary>
        public bool HideWhosIn { get; set; }
    }
}
