using Schedule.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// Small web addresses for signing out (and, on your own PC only, a quick sign-in for testing).
/// </summary>
public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this WebApplication app)
    {
        RouteGroupBuilder account = app.MapGroup("/account");

        account.MapPost("/logout", async (SignInManager<AppUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return TypedResults.LocalRedirect("~/account/login");
        });

        // Development only: sign in as one of the sample accounts without typing a password
        if (app.Environment.IsDevelopment())
        {
            account.MapGet("/dev-login", async (
                [FromQuery] string email,
                [FromQuery] string? returnUrl,
                UserManager<AppUser> userManager,
                SignInManager<AppUser> signInManager) =>
            {
                AppUser? user = await userManager.FindByEmailAsync(email);
                if (user == null)
                {
                    return Results.NotFound();
                }

                await signInManager.SignInAsync(user, isPersistent: false);
                return Results.LocalRedirect(SafeLocalUrl(returnUrl));
            });
        }
    }

    /// <summary>Only allow redirects back into this app (never to another website).</summary>
    public static string SafeLocalUrl(string? url) =>
        !string.IsNullOrEmpty(url) && url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\")
            ? url
            : "/";
}
