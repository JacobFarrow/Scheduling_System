using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Byui.Schedule.Core;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Infrastructure;
using Byui.Extensions.Configuration.AzureAuthentication.Common;
using Byui.Extensions.Configuration.AzureAuthentication.WebApi;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSwag;
using NSwag.Generation.Processors.Security;
using Serilog.Core.Enrichers;
using Serilog.Enrichers.AspNetCore.HttpContext;

namespace Byui.Schedule.Api.Common
{
    public static class Configurer
    {
        public static void ConfigureApi(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
        {
            // Add Settings and validate them. https://learn.microsoft.com/en-us/dotnet/core/extensions/options#options-validation
            services.Configure<Settings>(config).AddOptionsWithValidateOnStart<Settings>().ValidateDataAnnotations();

            // Add Settings and all implemented interfaces to Dependency Injection so you can just get the specific interface or settings object directly instead of having to use the IOptionsSnapshot.
            services.AddTransient<Settings>(cfg => cfg.GetRequiredService<IOptionsSnapshot<Settings>>().Value);
            typeof(Settings).GetInterfaces().ToList().ForEach(t => services.AddTransient(t, cfg => cfg.GetRequiredService<IOptionsSnapshot<Settings>>().Value));

            // set current user
            services.AddScoped<ICurrentUserService, ApiCurrentUserService>();

            ConfigureSwagger(services, config);
            AddAuthenticationAndAuthorization(services, config);

            services.AddApplicationCore();
            services.AddInfrastructure(config);
        }

        /// <summary>
        /// Add BYUI User data to logging.
        /// </summary>
        /// <remarks>
        /// Note user data is not logged for unhandled exceptions. Possibly because the context has gone out of scope by the time the unhandled exceptions are logged.
        /// </remarks>
        /// <param name="app"></param>
        public static void AddByuiUserDataToLogging(this IApplicationBuilder app)
        {
            app.UseSerilogLogContext(options => options.EnrichersForContextFactory = context =>
            {
                HttpRequest req = context.Request;
                req.EnableBuffering();
                req.Body.Position = 0;
                string content;
                using (var reader = new StreamReader(req.Body, Encoding.UTF8, false, 1024, true))
                {
                    content = reader.ReadToEndAsync().Result;
                }
                req.Body.Position = 0;

                return new[]
                {
                    new PropertyEnricher("I-Number", context.User.Inumber()),
                    new PropertyEnricher("Claims", string.Join(';', context.User.Claims.Select(c => $"{c.Type}={c.Value}"))),
                    new PropertyEnricher("Body", content)
                };
            });
        }

        private static void ConfigureSwagger(IServiceCollection services, IConfiguration config)
        {
            services.AddOpenApiDocument(options =>
            {
                options.PostProcess = doc =>
                {
                    doc.Info.Version = "v1";
                    doc.Info.Title = "Schedule.Api";
                    doc.Info.Description = "API for Schedule.Api application";
                };

                // This allows the API to be tried out using the raw Access Token.
                // Third-parties can do this to test things out once they've used something like Postman to get a valid JWT token.
                options.DocumentProcessors.Add(new SecurityDefinitionAppender("Third Parties: Bearer", Enumerable.Empty<string>(),
                    new OpenApiSecurityScheme
                    {
                        Type = OpenApiSecuritySchemeType.Http,
                        Scheme = "bearer",
                        BearerFormat = "JWT",
                        Description = "JWT Authorization header using the Bearer scheme. Paste in the token below."
                    }));

                // This allows a BYU-Idaho Software Engineer to just click a button, authenticate to Azure, and be able to call the API.
                options.DocumentProcessors.Add(new SecurityDefinitionAppender("BYU-Idaho Software Engineers:", Enumerable.Empty<string>(),
                    new OpenApiSecurityScheme
                    {
                        Type = OpenApiSecuritySchemeType.OAuth2,
                        Flows = new OpenApiOAuthFlows
                        {
                            AuthorizationCode = new OpenApiOAuthFlow
                            {
                                AuthorizationUrl = AzureWebApiUtilities.GetAuthorizationEndpoint(),
                                TokenUrl = AzureWebApiUtilities.GetTokenEndpoint(),
                                Scopes = new Dictionary<string, string>
                                {
                                    { AzureWebApiUtilities.GetSoftwareEngineerScope(config["Azure:ClientId"]), "BYU-Idaho Software Engineer Access" }
                                }
                            }
                        }
                    }));
            });
        }

        private static void AddAuthenticationAndAuthorization(IServiceCollection services, IConfiguration config)
        {
            services.AddByuiAzureWebApiAuthentication(config);

            // TODO set up your policies based on your application roles; you want to allow "Software Engineer" so we can test via Postman without using some third party's credentials
            services.AddAuthorization(options =>
            {
                options.AddPolicy(Security.Policies.ExampleFunctionAccess, policy =>
                    policy.RequireRole(Security.ApplicationRoles.ExampleFunction, Security.ApplicationRoles.SoftwareEngineer));
            });
        }
    }
}