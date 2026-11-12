using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Options;

namespace Byui.Schedule.BlazorWebApp.Common;

/// <summary>
/// Custom authentication state provider for impersonation scenarios
/// Follows ASP.NET Core 8.0 Blazor security documentation patterns
/// https://learn.microsoft.com/en-us/aspnet/core/blazor/security/authentication-state?view=aspnetcore-8.0&pivots=server
/// </summary>
public class UserAuthStateProvider(
    IHttpContextAccessor httpContextAccessor,
    ILogger<UserAuthStateProvider> logger,
    IOptionsSnapshot<Settings> settings,
    IHostEnvironment environment) : AuthenticationStateProvider
{
    private readonly IHttpContextAccessor _httpContextAccessor = httpContextAccessor;
    private readonly ILogger<UserAuthStateProvider> _logger = logger;
    private readonly IOptionsSnapshot<Settings> _settings = settings;
    private readonly IHostEnvironment _environment = environment;
    private AuthenticationState? _cachedState;
    private bool _forceRefresh = true;

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        Settings settingsValue = _settings.Value;

        // Always check fresh state on first call or when forced
        if (!_forceRefresh && _cachedState != null)
        {
            return Task.FromResult(_cachedState);
        }

        // Whoever is actually signed in (the login cookie) comes first. When impersonating this is the
        // pretend user picked at sign-in, so switching between pretend users (auth/switch) works.
        ClaimsPrincipal? signedIn = _httpContextAccessor.HttpContext?.User;
        if (signedIn?.Identity?.IsAuthenticated == true)
        {
            _forceRefresh = false;
            _cachedState = new AuthenticationState(signedIn);
            return Task.FromResult(_cachedState);
        }

        _forceRefresh = false;

        ClaimsPrincipal user;

        // Nobody signed in yet: when impersonating, fall back to the default pretend user from settings
        if (settingsValue.Impersonate && settingsValue.ImpersonatedUser != null)
        {
            // Always create a new ClaimsPrincipal from impersonated user (no cache)
            IEnumerable<Claim> claims = settingsValue.ImpersonatedUser.ToClaims();
            var claimsList = claims.ToList();
            
            var identity = new ClaimsIdentity(claimsList, "Impersonation", ClaimTypes.Name, ClaimTypes.Role);
            user = new ClaimsPrincipal(identity);
            _logger.LogInformation("Impersonation enabled: using fresh impersonated user from settings");
            
            // In development, never cache impersonated state to ensure it's always fresh
            var authState = new AuthenticationState(user);
            
            if (_environment.IsDevelopment())
            {
                return Task.FromResult(authState); // Don't cache in development
            }
            else
            {
                _cachedState = authState;
                return Task.FromResult(_cachedState);
            }
        }
        else
        {
            user = _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(new ClaimsIdentity());
            _logger.LogInformation("Using HTTP context user or anonymous user");
        }
        
        _cachedState = new AuthenticationState(user);
        return Task.FromResult(_cachedState);
    }

    /// <summary>
    /// Notifies that the authentication state has changed.
    /// Called when login/logout occurs to force a re-evaluation of the user's identity.
    /// </summary>
    public void NotifyAuthenticationStateChanged()
    {
        _logger.LogInformation("Authentication state change notification triggered - forcing refresh");
        _forceRefresh = true;
        _cachedState = null;
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }
}