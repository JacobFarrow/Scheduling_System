using Schedule.BlazorWebApp.Services;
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

        // Finishes a sign-in started on a live page (sign-in, choose password, setup): swaps the one-time
        // ticket for the login cookie, then goes on to the next page.
        account.MapGet("/complete-login", async (
            [FromQuery] string ticket,
            [FromQuery] string? returnUrl,
            SignInTicketService tickets,
            UserManager<AppUser> userManager,
            SignInManager<AppUser> signInManager) =>
        {
            SignInTicketService.Ticket? redeemed = tickets.Redeem(ticket);
            AppUser? user = redeemed == null ? null : await userManager.FindByIdAsync(redeemed.UserId);
            if (redeemed == null || user == null)
            {
                // Expired or already used: just sign in again
                return Results.LocalRedirect("~/account/login");
            }

            await signInManager.SignInAsync(user, isPersistent: redeemed.RememberMe);

            string next = SafeLocalUrl(returnUrl);
            return Results.LocalRedirect(user.MustChangePassword
                ? $"/account/change-password?returnUrl={Uri.EscapeDataString(next)}"
                : next);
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
