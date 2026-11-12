using Byui.ApiClients.Schedule;
using Byui.Extensions.Configuration.ApiClient.Authentication;
using Byui.Extensions.Configuration.ApiClient.Configuration;
using Byui.Extensions.Configuration.ApiClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Byui.ApiClients.Schedule
{
    public static class ScheduleApiExtensions
    {
        /// <summary>
        /// Unique identifier for your API so that dependency injection is correctly configured by the API plumbing nuget
        /// </summary>
        private const string ApiDependencyInjectionKey = "Byui.Apis.ScheduleApi";

        // Update these to your API's URLs and Client IDs; make sure they include the trailing slash, otherwise the requests will fail
        private const string ApiUrlProduction = "TODO: Add Production API URL/ like: https://apiprod.byui.edu/identity-management/v2/";
        private const string ApiUrlStaging = "TODO: Add Staging API URL/ like: https://apidev.byui.edu/identity-management/v2/";

        // Client IDs of your production and non-production app registrations that represent your API
        private const string ClientIdProduction = "TODO: Add API Prod Client ID";
        private const string ClientIdNonProduction = "TODO: Add API Dev Client ID";

        /// <summary>
        /// If the consumer has specified they want to use a debugging URL and all conditions that must be met to allow for it are satisfied,
        /// will be set and then all calls will be sent to this URI instead of the provided environment's URI.
        /// </summary>
        private static Uri? _debuggingUri;

        /// <summary>
        /// As an API developer, you might find times when you'd like to debug your API as it is called by another system on your local machine. We'll allow for it
        /// by having a specific URL defined in your configuration, but it will only be used if the Debugger is actually attached to the process.
        /// </summary>
        /// <param name="config"></param>
        /// <returns>A Uri containing the URL of the API on the local box, NULL if any of the conditions to allow debugging are not met</returns>
        private static void CheckForAndSetDebuggingUri(IConfiguration config)
        {
            string? debuggingUrl = config["ApiUrlScheduleDebugging"];
            if (!System.Diagnostics.Debugger.IsAttached || string.IsNullOrEmpty(debuggingUrl))
            {
                return;
            }

            try
            {
                var debuggingUri = new Uri(debuggingUrl);
                if (debuggingUri.Host != "localhost")
                {
                    return;
                }

                // since this is only used for debugging scenarios, OK leaving in the WriteLine()s
                Console.WriteLine($"Using debugging url: {debuggingUri}");
                System.Diagnostics.Debug.WriteLine($"Using debugging url: {debuggingUri}");
                _debuggingUri = debuggingUri;
            }
            catch
            {
                // Don't do anything if it fails, just let _debuggingUri remain null.
            }
        }

        /// <summary>
        /// Gets the server that our service should be hosted on, based on the environment.
        /// </summary>
        /// <param name="environment"></param>
        /// <returns></returns>
        private static string GetApiAddress(ApiEnvironment environment)
        {
            // always check for debugging URL first, since it "overrides" the environment that is sent
            if (_debuggingUri != null)
            {
                return _debuggingUri.ToString();
            }

            switch (environment)
            {
                case ApiEnvironment.Production:
                    return ApiUrlProduction;
                case ApiEnvironment.Staging:
                    return ApiUrlStaging;
                default:
                    throw new ArgumentException("Unknown API environment", nameof(environment));
            }
        }

        /// <summary>
        /// Gets the setup parameters we need to use for the API Plumbing.
        /// </summary>
        /// <returns></returns>
        private static ApiSetupParameters GetApiSetupParameters()
        {
            return new ApiSetupParameters()
            {
                ApiDependencyInjectionKey = ApiDependencyInjectionKey,
                ApiClientIdProduction = ClientIdProduction,
                ApiClientIdNonProduction = ClientIdNonProduction
            };
        }

        /// <summary>
        /// Adds the HttpClient for the given client and implementation, using the provided dependencyInjectionKey to get the ApiOptions and ApiMessageHandler.
        /// </summary>
        /// <param name="services"></param>
        /// <returns></returns>
        private static IServiceCollection AddHttpClient<TApiInterface, TApiImplementation>(this IServiceCollection services) where TApiInterface : class where TApiImplementation : class, TApiInterface
        {
            services.AddHttpClient<TApiInterface, TApiImplementation>((provider, client) =>
            {
                var apiOptions = provider.GetRequiredKeyedService<ApiOptions>(ApiDependencyInjectionKey);

                client.BaseAddress = new Uri(GetApiAddress(apiOptions.ApiEnvironment));
                client.Timeout = apiOptions.ApiTimeoutSeconds.HasValue
                    ? TimeSpan.FromSeconds(apiOptions.ApiTimeoutSeconds.Value)
                    : client.Timeout; // Use default if not specified
            })
            .AddHttpMessageHandler(x => x.GetRequiredKeyedService<ApiMessageHandler>(ApiDependencyInjectionKey));
            return services;
        }

        /// <summary>
        /// Adds the Schedule API clients into dependency injection, configuring it based on the ApiOptions action. If you've provided an IApiOptions those values
        /// will be used on the ApiOptions that are configured, except for those you explicitly set in the Action.
        /// </summary>
        /// <param name="services"></param>
        /// <param name="config"></param>
        /// <param name="setupApiOptions"></param>
        /// <returns></returns>
        public static IServiceCollection AddScheduleApi(this IServiceCollection services, IConfiguration config, Action<ApiOptions>? setupApiOptions = null)
        {
            CheckForAndSetDebuggingUri(config);

            return services.AddApiPlumbing(config, GetApiSetupParameters(), setupApiOptions)
                // TODO If you have multiple API Controllers, you'll need an AddHttpClient line for each one.
                //.AddHttpClient<IAdditionalApiClient, AdditionalApiClient>()
                // TODO Change this example client to your API Client.
                .AddHttpClient<IExampleApiClient, ExampleApiClient>();
        }
    }
}
