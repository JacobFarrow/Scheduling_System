using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Byui.Schedule.BlazorWebApp.Common;

namespace Byui.Schedule.BlazorWebApp.Controllers;

[Route("[controller]")]
public class AuthController(
    IHostEnvironment hostEnvironment,
    IAuthorizationSettings authorizationSettings,
    ILogger<AuthController> logger,
    IServiceProvider serviceProvider) : Controller
{
    private readonly IHostEnvironment _hostEnvironment = hostEnvironment;
    private readonly IAuthorizationSettings _authorizationSettings = authorizationSettings;
    private readonly ILogger<AuthController> _logger = logger;
    private readonly IServiceProvider _serviceProvider = serviceProvider;

    [HttpGet("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromQuery] string returnUrl = "", [FromQuery(Name = "as")] string? asInumber = null)
    {
        _logger.LogInformation("Login endpoint called. ReturnUrl: {ReturnUrl}", returnUrl ?? "null");

        if (_hostEnvironment.IsDevelopment() && _authorizationSettings.Impersonate)
        {
            _logger.LogInformation("Handling impersonation login");

            User user = PickImpersonatedUser(asInumber);
            var claimsIdentity = new ClaimsIdentity(user.ToClaims(), CookieAuthenticationDefaults.AuthenticationScheme);
            var claimsPrincipal = new ClaimsPrincipal(claimsIdentity);

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, claimsPrincipal);

            NotifyAuthenticationStateChanged("login");

            string safeReturnUrl = GetSafeReturnUrl(returnUrl ?? "");
            _logger.LogInformation("Redirecting to: {ReturnUrl}", safeReturnUrl);
            return Redirect(safeReturnUrl);
        }
        else
        {
            string safeReturnUrl = GetSafeReturnUrl(returnUrl ?? "");
            string callbackUrl = Url.Action(nameof(ExternalLoginCallback), "Auth", new { returnUrl = safeReturnUrl }, Request.Scheme) ?? null!;
            var authProperties = new AuthenticationProperties
            {
                RedirectUri = callbackUrl
            };

            _logger.LogInformation("Initiating external authentication challenge with callback URL: {CallbackUrl}", callbackUrl);
            return Challenge(authProperties);
        }
    }

    /// <summary>
    /// Development only: sign in as a different pretend user (from ImpersonatedUsers in appsettings.Development.json),
    /// so you can try the app as a boss or as a coworker without editing settings.
    /// </summary>
    [HttpGet("switch")]
    [AllowAnonymous]
    public async Task<IActionResult> Switch([FromQuery(Name = "as")] string asInumber, [FromQuery] string? returnUrl = null)
    {
        if (!_hostEnvironment.IsDevelopment() || !_authorizationSettings.Impersonate)
        {
            return NotFound();
        }

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return await Login(returnUrl ?? "/", asInumber);
    }

    private User PickImpersonatedUser(string? inumber)
    {
        List<User> users = _authorizationSettings.ImpersonatedUsers ?? [];

        return users.FirstOrDefault(u => u.INumber == inumber)
               ?? _authorizationSettings.ImpersonatedUser
               ?? users.FirstOrDefault()
               ?? new User();
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout([FromQuery] string? returnUrl = null)
    {
        _logger.LogInformation("Logout endpoint called");

        if (_hostEnvironment.IsDevelopment() && _authorizationSettings.Impersonate)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
        else
        {
            await HttpContext.SignOutAsync();
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }

        NotifyAuthenticationStateChanged("logout");

        string safeReturnUrl = GetSafeReturnUrl(returnUrl ?? "");
        return Redirect(safeReturnUrl);
    }

    [HttpGet("external-login-callback")]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLoginCallback([FromQuery] string? returnUrl = null)
    {
        _logger.LogInformation("External login callback called with return URL: {ReturnUrl}", returnUrl ?? "null");

        AuthenticateResult result = await HttpContext.AuthenticateAsync();

        if (result.Succeeded)
        {
            _logger.LogInformation("External authentication succeeded for user: {UserName}", result.Principal?.Identity?.Name);
            NotifyAuthenticationStateChanged("external login");
            string safeReturnUrl = GetSafeReturnUrl(returnUrl ?? "");
            return Redirect(safeReturnUrl);
        }
        else
        {
            _logger.LogWarning("External authentication failed");
            return Redirect("/");
        }
    }

    private void NotifyAuthenticationStateChanged(string source)
    {
        try
        {
            AuthenticationStateProvider authStateProvider = _serviceProvider.GetService<AuthenticationStateProvider>() ?? null!;
            if (authStateProvider is UserAuthStateProvider customAuthStateProvider)
            {
                customAuthStateProvider.NotifyAuthenticationStateChanged();
                _logger.LogInformation("Notified authentication state provider of {Source}", source);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify authentication state provider on {Source}", source);
        }
    }

    private string GetSafeReturnUrl(string returnUrl) =>
        string.IsNullOrEmpty(returnUrl) || !Url.IsLocalUrl(returnUrl)
            ? "/"
            : returnUrl;
}