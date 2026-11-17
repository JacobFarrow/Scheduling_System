namespace Schedule.BlazorWebApp.Common;

public static class Security
{
    /// <summary>
    /// The roles an account can have. Bosses set these on the People page.
    /// </summary>
    public static class Roles
    {
        /// <summary>Coworkers: enter their own hours and add meetings.</summary>
        public const string Employee = "Employee";

        /// <summary>Supervisors: everything coworkers can do, plus manage people and all meetings, and view reports.</summary>
        public const string Boss = "Boss";

        public static readonly string[] All = [Employee, Boss];
    }

    /// <summary>
    /// The permission rules pages use (see Configurer for what each one requires).
    /// </summary>
    public static class Policies
    {
        /// <summary>Coworkers and supervisors: their own schedule, the Team calendar and meetings.</summary>
        public const string Staff = "Staff";

        /// <summary>Supervisors only: People and Reports, and changing any meeting.</summary>
        public const string Boss = "Boss";
    }
}
