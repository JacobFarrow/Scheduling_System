using Byui.Schedule.Core.Common;
using Byui.Schedule.Core.Entities.Common;
using Byui.Schedule.Infrastructure.Common;
using Byui.Schedule.Infrastructure.Persistence;
using Byui.Schedule.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Byui.Schedule.Infrastructure
{
    public static class DependencyInjection
    {
        /// <summary>
        /// Configures dependency injection for our infrastructure layer.
        /// </summary>
        /// <param name="services"></param>
        /// <param name="configuration"></param>
        /// <returns></returns>
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            AddDatabase(services, configuration);

            services.AddScoped<IClock, Clock>();

            // Infrastructure Services
            //TODO: Add references to Soa Services/Nugets if needed.

            // TODO put your classes here

            return services;
        }

        /// <summary>
        /// Adds the actual database or an in-memory one if the connection string can't be found.
        /// </summary>
        /// <param name="services"></param>
        /// <param name="configuration"></param>
        private static void AddDatabase(IServiceCollection services, IConfiguration configuration)
        {
            // Check the configuration for a connection string (in a couple of different places)
            string connectionString = configuration.GetConnectionString("ConnectionString");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                connectionString = configuration.GetValue<string>("ConnectionString");
            }

            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                services.AddDbContext<ApplicationDbContext>(options =>
                    options.UseSqlServer(connectionString, b => b.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName)));
            }

            services.AddScoped<IApplicationDbContext>(provider => provider.GetService<ApplicationDbContext>());
        }
    }
}
