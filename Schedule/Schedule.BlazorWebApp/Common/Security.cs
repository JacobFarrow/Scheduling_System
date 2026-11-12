namespace Byui.Schedule.BlazorWebApp.Common;

public class Security
{
    /// <summary>
    /// These constants must match the roles that your Azure App Registration is configured to release.
    /// </summary>
    public static class ApplicationRoles
    {
        public const string Student = "Users.Student";
        public const string Employee = "Users.Employee";
        public const string NotAuthorized = "Users.NotAuthorized";

        public const string Admin = "Users.Admin";
    }

    /// <summary>
    /// Contains the policy names that are used in the Web Blazor App.
    /// </summary>
    /// <remarks>
    /// NOTE: If you apply more than one policy on an endpoint, then ALL policies must be satisfied.
    /// </remarks>
    public static class Policies
    {
        public const string ViewAdmin = "ViewAdmin";

        /// <summary>Coworkers and bosses: can see and edit their own schedule.</summary>
        public const string Staff = "Staff";

        /// <summary>Bosses only: can see everyone's schedule and manage meetings.</summary>
        public const string Boss = "Boss";
        public const string NotAuthorized = "NotAuthorized";
    }
}
