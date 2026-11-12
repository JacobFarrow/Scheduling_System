using Byui.Schedule.BlazorWebApp.Common.Menu;
using Byui.Schedule.BlazorWebApp.Services;
using Byui.Schedule.Core;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Infrastructure;
using Byui.Extensions.Configuration.AzureAuthentication.WebApp;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.Options;
using MudBlazor.Services;

namespace Byui.Schedule.BlazorWebApp.Common;

public static class Configurer
{
    public static void ConfigureWeb(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        // Add Settings and validate them. https://learn.microsoft.com/en-us/dotnet/core/extensions/options#options-validation
        services.Configure<Settings>(config).AddOptionsWithValidateOnStart<Settings>().ValidateDataAnnotations();

        // Add Settings and all implemented interfaces to Dependency Injection so you can just get the specific interface or settings object directly instead of having to use the IOptionsSnapshot.
        services.AddTransient(cfg => cfg.GetRequiredService<IOptionsSnapshot<Settings>>().Value);
        typeof(Settings).GetInterfaces().ToList().ForEach(t => services.AddTransient(t, cfg => cfg.GetRequiredService<IOptionsSnapshot<Settings>>().Value));

        // Bind settings once at startup to get application running, while running the rest of the application will use the settings from the IOptionsSnapshot configured above.
        var settings = new Settings();
        config.Bind(settings);

        // set current user
        services.AddScoped<UserClaimsPrincipal>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        // Add the circuit handler
        services.AddScoped<CircuitHandler, UserCircuitHandler>();

        services.AddScoped<ApplicationService>();
        services.AddScoped<ReportExporter>();
        services.AddScoped<HeaderFooterService>();
        services.AddHttpClient<HeaderFooterService>();
        services.AddMemoryCache();

        // MudBlazor UI components (dialogs, snackbars, pickers, ...)
        services.AddMudServices();

        // TODO: Remove this if you do not need a menu, or define your menu in Common/Menu/MenuDefault.cs
        services.AddSingleton(sp => new MenuState
        {
            MenuItems = MenuDefault.GetDefaultMenu()
        });

        // https://learn.microsoft.com/en-us/aspnet/core/blazor/security/authentication-state?view=aspnetcore-9.0&pivots=server#implement-a-custom-authenticationstateprovider
        // Register custom authentication state provider for impersonation
        services.AddScoped<AuthenticationStateProvider, UserAuthStateProvider>();

        services.AddApplicationCore();
        services.AddInfrastructure(config);

        ConfigureAuthenticationAndAuthorization(services, config, settings, env);

        services.AddLogging((configure) => {});
    }

    private static void ConfigureAuthenticationAndAuthorization(IServiceCollection services, IConfiguration config,
        Settings settings, IHostEnvironment env)
    {
        if (settings.Impersonate && env.IsDevelopment())
        {
            services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
            {
                options.LoginPath = "/auth/login";
                options.AccessDeniedPath = "/account/accessdenied";
            });
        }
        else
        {
            services.AddByuiAzureWebAppAuthentication(config, new AzureWebAppAuthenticationOptions());
        }

        // https://learn.microsoft.com/en-us/dotnet/api/microsoft.extensions.dependencyinjection.policyservicecollectionextensions.addauthorizationbuilder?view=aspnetcore-10.0
        // https://learn.microsoft.com/en-us/aspnet/core/diagnostics/asp0025?view=aspnetcore-9.0
        services.AddAuthorizationBuilder()
            .AddPolicy(Security.Policies.Staff, policy =>
                policy.RequireRole(Security.ApplicationRoles.Employee, Security.ApplicationRoles.Admin))
            // If someone has both roles, being a boss wins (bosses don't keep a schedule)
            .AddPolicy(Security.Policies.Worker, policy =>
                policy.RequireAssertion(ctx =>
                    ctx.User.IsInRole(Security.ApplicationRoles.Employee) &&
                    !ctx.User.IsInRole(Security.ApplicationRoles.Admin)))
            .AddPolicy(Security.Policies.Boss, policy =>
                policy.RequireRole(Security.ApplicationRoles.Admin));
    }
}