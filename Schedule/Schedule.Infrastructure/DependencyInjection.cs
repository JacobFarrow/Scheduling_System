using Schedule.Core.Common;
using Schedule.Core.Entities.Common;
using Schedule.Infrastructure.Common;
using Schedule.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Schedule.Infrastructure
{
    public static class DependencyInjection
    {
        /// <summary>
        /// Registers the database and the clock.
        /// </summary>
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            AddDatabase(services, configuration);

            services.AddScoped<IClock, Clock>();

            return services;
        }

        /// <summary>
        /// Picks the database from "Database:Provider" in the settings:
        /// <list type="bullet">
        /// <item><b>Sqlite</b> (the default): the whole database is one file, so no database server is needed.
        /// Used when running on your own PC.</item>
        /// <item><b>SqlServer</b>: Azure SQL (or any SQL Server). Used on the real site.</item>
        /// </list>
        /// "ConnectionStrings:ConnectionString" says where the database is. On Azure it's set in the
        /// App Service's settings, never in this code.
        /// </summary>
        private static void AddDatabase(IServiceCollection services, IConfiguration configuration)
        {
            string connectionString = configuration.GetConnectionString("ConnectionString");
            bool sqlServer = string.Equals(configuration["Database:Provider"], "SqlServer", StringComparison.OrdinalIgnoreCase);

            if (sqlServer)
            {
                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    throw new InvalidOperationException(
                        "Database:Provider is SqlServer but ConnectionStrings:ConnectionString isn't set. " +
                        "On Azure, add it under the App Service's Environment variables > Connection strings.");
                }

                // Azure SQL can briefly drop connections (e.g. during maintenance); retry a few times instead of failing
                services.AddDbContext<ApplicationDbContext, SqlServerApplicationDbContext>(options =>
                    options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(maxRetryCount: 5)));
            }
            else
            {
                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    connectionString = "Data Source=schedule.db";
                }

                services.AddDbContext<ApplicationDbContext, SqliteApplicationDbContext>(options =>
                    options.UseSqlite(connectionString));
            }

            // The app's services get a fresh connection for each job from this (see IApplicationDbContextFactory).
            // The shared ApplicationDbContext above is only used by the sign-in system and at startup.
            Type contextType = sqlServer ? typeof(SqlServerApplicationDbContext) : typeof(SqliteApplicationDbContext);
            services.AddScoped<IApplicationDbContextFactory>(provider => new ApplicationDbContextFactory(provider, contextType));
        }
    }
}
