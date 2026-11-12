namespace Schedule.BlazorWebApp.Common;

public static class Security
{
    /// <summary>
    /// The roles an account can have. Bosses set these on the People page.
    /// </summary>
    public static class Roles
    {
        /// <summary>Coworkers: enter their own hours.</summary>
        public const string Employee = "Employee";

        /// <summary>Bosses: manage people and meetings, view reports. No schedule of their own.</summary>
        public const string Boss = "Boss";

        public static readonly string[] All = [Employee, Boss];
    }

    /// <summary>
    /// The permission rules pages use (see Configurer for what each one requires).
    /// </summary>
    public static class Policies
    {
        /// <summary>Coworkers and bosses: can see the Team calendar.</summary>
        public const string Staff = "Staff";

        /// <summary>Coworkers who aren't bosses: have their own schedule (My Schedule).</summary>
        public const string Worker = "Worker";

        /// <summary>Bosses only: People, meetings and Reports.</summary>
        public const string Boss = "Boss";
    }
}
