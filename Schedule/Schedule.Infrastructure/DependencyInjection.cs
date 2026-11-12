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
        /// Uses SQLite: the whole database is one file (schedule.db by default), so no database server is needed.
        /// Change "ConnectionStrings:ConnectionString" in appsettings.json to put the file somewhere else.
        /// </summary>
        private static void AddDatabase(IServiceCollection services, IConfiguration configuration)
        {
            string connectionString = configuration.GetConnectionString("ConnectionString");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                connectionString = "Data Source=schedule.db";
            }

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(connectionString, b => b.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName)));

            services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());
        }
    }
}
