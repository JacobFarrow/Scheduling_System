using System;
using Byui.Extensions.Configuration.AzureTokenCredential;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

namespace Byui.Schedule.Api
{
    public class Program
    {
        public static void Main(string[] args)
        {
            try
            {
                IHost app = CreateHostBuilder(args).Build();
    
                // Fix Azure Authentication Race Condition
                FixMicrosoftIdentityOptionsMonitorRaceCondition(app.Services);
    
                app.Run();
            }
            catch (Exception ex)
            {
                Log.Fatal(ex, "Application start-up failed");
                throw;
            }
            finally
            {
                Log.CloseAndFlush();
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
                .ConfigureWebHostDefaults(webBuilder =>
                {
                    webBuilder.UseStartup<Startup>();
                })
                // this hooks up Serilog AND sets it up to automatically log unhandled exceptions
                .UseSerilog((context, configuration) => configuration.ReadFrom.Configuration(context.Configuration));

        /// <summary>
        /// Set up options early to attempt to avoid authentication race condition causing the error:
        /// "Collection was modified; enumeration operation may not execute." with the stack trace pointing to the Authentication Middleware.
        /// </summary>
        /// <remarks>
        /// The GitHub issues claim this has been fixed for dotnet 7.0 and on, so it may not be needed in the future.
        /// Initially watched the issue here: <see href="https://github.com/AzureAD/microsoft-identity-web/issues/1957"/>
        /// Which referred to a work around here: <see href="https://github.com/AzureAD/microsoft-identity-web/issues/1995#issuecomment-1374281775"/>
        /// </remarks>
        /// <param name="services"></param>
        private static void FixMicrosoftIdentityOptionsMonitorRaceCondition(IServiceProvider services)
        {
            var options = services.GetService<IOptionsMonitor<OpenIdConnectOptions>>();

            // By initializing the options before the application starts, we ensure that
            // no race condition can occur.
            options.Get(OpenIdConnectDefaults.AuthenticationScheme);
        }
    }
}
