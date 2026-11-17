using Schedule.Core.Common;
using Schedule.Infrastructure.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Schedule.Infrastructure.Persistence
{
    /// <summary>
    /// The database as a SQLite file (running on your own PC). Its migrations are in Persistence/Migrations/Sqlite.
    /// </summary>
    public sealed class SqliteApplicationDbContext(
        DbContextOptions<SqliteApplicationDbContext> options, IClock clock, ICurrentUserService currentUserService)
        : ApplicationDbContext(options, clock, currentUserService);

    /// <summary>
    /// The database on SQL Server (Azure SQL on the real site). Its migrations are in Persistence/Migrations/SqlServer.
    /// </summary>
    public sealed class SqlServerApplicationDbContext(
        DbContextOptions<SqlServerApplicationDbContext> options, IClock clock, ICurrentUserService currentUserService)
        : ApplicationDbContext(options, clock, currentUserService);

    // ---------- for "dotnet ef migrations add" (never used by the running app) ----------

    public class SqliteDesignTimeFactory : IDesignTimeDbContextFactory<SqliteApplicationDbContext>
    {
        public SqliteApplicationDbContext CreateDbContext(string[] args) => new(
            new DbContextOptionsBuilder<SqliteApplicationDbContext>().UseSqlite("Data Source=design-time.db").Options,
            new Clock(new ConfigurationBuilder().Build()), new DesignTimeUser());
    }

    public class SqlServerDesignTimeFactory : IDesignTimeDbContextFactory<SqlServerApplicationDbContext>
    {
        public SqlServerApplicationDbContext CreateDbContext(string[] args) => new(
            new DbContextOptionsBuilder<SqlServerApplicationDbContext>()
                .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=ScheduleDesignTime;Trusted_Connection=True").Options,
            new Clock(new ConfigurationBuilder().Build()), new DesignTimeUser());
    }

    internal sealed class DesignTimeUser : ICurrentUserService
    {
        public string UserId => "design-time";
        public string Name => "design-time";
    }
}
