using System.Linq;
using Byui.Schedule.Console.Tasks;
using Byui.Schedule.Core;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Byui.Schedule.Console.Common
{
    public static class Configurer
    {
        public static void ConfigureConsole(this IServiceCollection services, IConfiguration config)
        {
            // Add Settings and validate them. https://learn.microsoft.com/en-us/dotnet/core/extensions/options#options-validation
            services.Configure<Settings>(config).AddOptionsWithValidateOnStart<Settings>().ValidateDataAnnotations();

            // Add Settings and all implemented interfaces to Dependency Injection so you can just get the specific interface or settings object directly instead of having to use the IOptionsSnapshot.
            services.AddTransient<Settings>(cfg => cfg.GetRequiredService<IOptionsSnapshot<Settings>>().Value);
            typeof(Settings).GetInterfaces().ToList().ForEach(t => services.AddTransient(t, cfg => cfg.GetRequiredService<IOptionsSnapshot<Settings>>().Value));

            // set current user
            services.AddScoped<ICurrentUserService, ConsoleCurrentUserService>();

            services.AddScoped<ExampleTask>();

            services.AddApplicationCore();
            services.AddInfrastructure(config);
        }
    }
}