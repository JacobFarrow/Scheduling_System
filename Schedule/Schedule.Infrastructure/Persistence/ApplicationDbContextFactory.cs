using Schedule.Core.Entities.Common;
using Microsoft.Extensions.DependencyInjection;

namespace Schedule.Infrastructure.Persistence
{
    /// <summary>
    /// Makes a fresh database connection (SQLite or SQL Server, whichever is set up) for each job.
    /// The caller disposes it when the job is done.
    /// </summary>
    public sealed class ApplicationDbContextFactory(IServiceProvider services, Type contextType) : IApplicationDbContextFactory
    {
        public IApplicationDbContext Create() =>
            // Fills in the database options, clock and signed-in user from the app's services
            (IApplicationDbContext)ActivatorUtilities.CreateInstance(services, contextType);
    }
}
