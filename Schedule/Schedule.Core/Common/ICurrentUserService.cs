namespace Schedule.Core.Common
{
    /// <summary>
    /// Who is using the app right now (used to record who created or changed things).
    /// </summary>
    public interface ICurrentUserService
    {
        /// <summary>The signed-in account's id, or empty if nobody is signed in.</summary>
        string UserId { get; }

        string Name { get; }
    }
}
