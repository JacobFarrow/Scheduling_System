namespace Schedule.Core.Entities.Common
{
    /// <summary>
    /// Makes a fresh, short-lived database connection for one job (load a week, save a meeting, ...).
    /// <para>
    /// In this kind of app (Blazor Server) one browser tab can run several jobs at the same time: the header and the page
    /// both loading, or someone clicking "next week" twice. One shared connection can only do one thing at a time, so
    /// each job gets its own. Use it like:
    /// <code>await using IApplicationDbContext db = _dbFactory.Create();</code>
    /// </para>
    /// </summary>
    public interface IApplicationDbContextFactory
    {
        IApplicationDbContext Create();
    }
}
