using Schedule.BlazorWebApp.Common.Identity;
using Schedule.BlazorWebApp.Services;
using Schedule.Core;
using Schedule.Core.Common;
using Schedule.Infrastructure;
using Schedule.Infrastructure.Identity;
using Schedule.Infrastructure.Persistence;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using MudBlazor.Services;

namespace Schedule.BlazorWebApp.Common;

public static class Configurer
{
    public static void ConfigureWeb(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        // The "Back soon" page: while maintenance is switched on, or if the database can't be reached
        services.AddMaintenancePage();

        // App settings (appsettings.json), checked at startup
        services.AddOptions<Settings>().Bind(config).ValidateDataAnnotations().ValidateOnStart();
        services.AddTransient(sp => sp.GetRequiredService<IOptionsSnapshot<Settings>>().Value);

        // Who is signed in (used to record who created/changed things)
        services.AddScoped<UserClaimsPrincipal>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<CircuitHandler, UserCircuitHandler>();

        // UI components and app services
        services.AddMudServices();
        services.AddScoped<ReportExporter>();
        services.AddScoped<ProfileService>();
        services.AddScoped<AccountEmails>();
        AddEmail(services, config);
        services.AddScoped<AccountService>();
        services.AddScoped<PasswordResetService>();
        services.AddScoped<GroupContext>();
        services.AddScoped<AnnouncementNotifier>();
        services.AddSingleton<TaskBoardNotifier>();
        services.AddSingleton<DocumentLinks>();
        services.AddScoped<DevDataSeeder>();
        services.AddMemoryCache();
        services.AddSingleton<SignInTicketService>();

        services.AddApplicationCore();
        services.AddInfrastructure(config);

        ConfigureAccounts(services);
    }

    /// <summary>
    /// Email through Azure Communication Services when "Email:ConnectionString" and "Email:SenderAddress" are set
    /// (on the Azure App Service). Otherwise no emails are sent and the app tells supervisors to pass details on themselves.
    /// </summary>
    private static void AddEmail(IServiceCollection services, IConfiguration config)
    {
        string? connectionString = config["Email:ConnectionString"];
        string? senderAddress = config["Email:SenderAddress"];

        if (!string.IsNullOrWhiteSpace(connectionString) && !string.IsNullOrWhiteSpace(senderAddress))
        {
            services.AddSingleton(new Azure.Communication.Email.EmailClient(connectionString));
            services.AddSingleton<IEmailSender>(sp => new AzureEmailSender(
                sp.GetRequiredService<Azure.Communication.Email.EmailClient>(),
                senderAddress,
                sp.GetRequiredService<ILogger<AzureEmailSender>>()));
        }
        else
        {
            services.AddSingleton<IEmailSender, NoEmailSender>();
        }
    }

    /// <summary>
    /// Sign-in accounts (ASP.NET Core Identity): email + password, stored in our own database.
    /// </summary>
    private static void ConfigureAccounts(IServiceCollection services)
    {
        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

        services.AddAuthentication(options =>
            {
                options.DefaultScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddIdentityCookies();

        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                // Long enough to be safe, without fussy symbol/capital rules
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                // 5 wrong passwords in a row locks the account for 10 minutes
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
                options.Lockout.AllowedForNewUsers = true;

                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddClaimsPrincipalFactory<AppUserClaimsPrincipalFactory>();

        // Re-check sign-ins against the database every minute (the default is 30), so disabling someone,
        // resetting their password or changing their role takes effect almost straight away
        services.Configure<SecurityStampValidatorOptions>(options =>
            options.ValidationInterval = TimeSpan.FromMinutes(1));

        // "Forgot password?" links stop working after 2 hours (the default is a whole day)
        services.Configure<DataProtectionTokenProviderOptions>(options =>
            options.TokenLifespan = TimeSpan.FromHours(2));

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "TeamSchedule.Auth";
            options.LoginPath = "/account/login";
            options.LogoutPath = "/account/logout";
            options.AccessDeniedPath = "/account/access-denied";
            options.ExpireTimeSpan = TimeSpan.FromDays(14);
            options.SlidingExpiration = true;
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(Security.Policies.Staff, policy =>
                policy.RequireRole(Security.Roles.Employee, Security.Roles.Boss))
            .AddPolicy(Security.Policies.Boss, policy =>
                policy.RequireRole(Security.Roles.Boss));
    }
}
