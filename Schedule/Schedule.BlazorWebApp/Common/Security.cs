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
        /// <summary>Coworkers and bosses: can see the Team calendar.</summary>
        public const string Staff = "Staff";

        /// <summary>Coworkers who aren't bosses: have their own schedule (My Schedule).</summary>
        public const string Worker = "Worker";

        /// <summary>Bosses only: manage meetings and view reports. Bosses don't have a schedule.</summary>
        public const string Boss = "Boss";
    }
}
