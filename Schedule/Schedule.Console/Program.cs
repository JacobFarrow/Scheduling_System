using System;
using System.Threading.Tasks;
using Byui.Schedule.Console.Common;
using Byui.Schedule.Console.Tasks;
using Byui.Extensions.Configuration.AzureTokenCredential;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace Byui.Schedule.Console
{
    class Program
    {
        static async Task Main(string[] args)
        {
            try
            {
                if (args.Length == 0)
                {
                    throw new ArgumentException("You must provide at least one argument.");
                }

                using IHost host = CreateHostBuilder(args)
                    .Build();

                using IServiceScope serviceScope = host.Services.CreateScope();
                // Validation doesn't happen automatically in console projects, so retrieve settings to ensure validation occurs.
                _ = serviceScope.ServiceProvider.GetRequiredService<Settings>();

                AbstractTask task = GetTask(serviceScope.ServiceProvider, args);
                await task.RunAsync();
            }
            finally
            {
                Log.CloseAndFlush();
            }
        }

        /// <summary>
        /// Get the task that should be ran based on the args
        /// </summary>
        /// <param name="serviceProvider"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        private static AbstractTask GetTask(IServiceProvider serviceProvider, string[] args)
        {
            switch (args[0].ToLower())
            {
                case ExampleTask.Trigger:
                    return serviceProvider.GetRequiredService<ExampleTask>();
                default:
                    throw new ArgumentException("Unknown args trigger");
            }
        }

        public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .ConfigureAppConfiguration((ctx, builder) =>
                {
                    // build the configuration in order to get key vault settings out
                    var interimConfiguration = builder.Build();
                    string azureKeyVaultDnsName = interimConfiguration["Azure:KeyVaultDnsName"];
                    string azureApplicationClientId = interimConfiguration["Azure:ClientId"];
                    var credential = AzureTokenCredentialFactory.Create(azureApplicationClientId);
                    if (!string.IsNullOrEmpty(azureKeyVaultDnsName) && !string.IsNullOrEmpty(azureApplicationClientId))
                    {
                        builder.AddAzureKeyVault(new Uri(azureKeyVaultDnsName), credential);
                    }
                })
                .ConfigureServices((hostContext, services) =>
                {
                    services.ConfigureConsole(hostContext.Configuration);
                }).ConfigureLogging((hostingContext, logging) =>
                {
                    logging.ClearProviders();
                    Log.Logger = new LoggerConfiguration()
                        .ReadFrom.Configuration(hostingContext.Configuration)
                        .CreateLogger();
                    logging.AddSerilog();
                });
    }
}
