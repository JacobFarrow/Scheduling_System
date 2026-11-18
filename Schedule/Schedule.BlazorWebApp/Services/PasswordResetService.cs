using System.Text;
using Schedule.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;

namespace Schedule.BlazorWebApp.Services;

/// <summary>
/// "Forgot password?": emails someone a link to choose a new password. The link works once and only for
/// 2 hours (set in Configurer). People who were removed from every group don't get one.
/// </summary>
public class PasswordResetService(UserManager<AppUser> users, AccountEmails emails, IMemoryCache cache, ILogger<PasswordResetService> logger)
{
    /// <summary>How long before the same email address can be sent another link (stops someone flooding an inbox).</summary>
    private static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Sends the link if there's an account for this email. The page always says the same thing either way, so it
    /// can't be used to find out who has an account. Returns the link itself (only so it can be shown when
    /// testing on your own PC without email), or null if nothing was sent.
    /// </summary>
    public async Task<string?> RequestAsync(string email, string siteUrl)
    {
        string key = "password-reset:" + email.Trim().ToUpperInvariant();
        if (cache.TryGetValue(key, out _))
        {
            return null;
        }
        cache.Set(key, true, Cooldown);

        AppUser? user = await users.FindByEmailAsync(email.Trim());
        if (user == null || IsRemoved(user))
        {
            return null;
        }

        string token = await users.GeneratePasswordResetTokenAsync(user);
        string code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        string link = $"{siteUrl.TrimEnd('/')}/account/reset-password?user={Uri.EscapeDataString(user.Id)}&code={code}";

        bool sent = await emails.SendPasswordResetAsync(user.DisplayName, user.Email ?? email, link);
        logger.LogInformation("Password reset link {Result} for user {UserId}", sent ? "emailed" : "not emailed", user.Id);
        return link;
    }

    /// <summary>Whether a reset link is still good, so the page can say so before they type a new password.</summary>
    public async Task<bool> IsLinkValidAsync(string? userId, string? code)
    {
        AppUser? user = string.IsNullOrEmpty(userId) ? null : await users.FindByIdAsync(userId);
        string? token = Decode(code);
        return user != null && token != null && !IsRemoved(user) &&
               await users.VerifyUserTokenAsync(user, users.Options.Tokens.PasswordResetTokenProvider,
                   UserManager<AppUser>.ResetPasswordTokenPurpose, token);
    }

    /// <summary>Sets the new password. Also undoes a lockout from too many wrong passwords.</summary>
    public async Task<(bool Success, string? Error)> ResetAsync(string? userId, string? code, string newPassword)
    {
        const string expired = "This link has expired or has already been used. Ask for a new one.";

        AppUser? user = string.IsNullOrEmpty(userId) ? null : await users.FindByIdAsync(userId);
        string? token = Decode(code);
        if (user == null || token == null || IsRemoved(user))
        {
            return (false, expired);
        }

        IdentityResult result = await users.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code == "InvalidToken")
                ? (false, expired)
                : (false, string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        // They chose this password themselves, so no need to change it again at sign-in
        user.MustChangePassword = false;
        await users.UpdateAsync(user);
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        return (true, null);
    }

    /// <summary>Removed from every group: their account is locked "forever" (see AccountService.SetActiveAsync).</summary>
    private static bool IsRemoved(AppUser user) =>
        user.LockoutEnd is { } end && end > DateTimeOffset.UtcNow.AddYears(1);

    private static string? Decode(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return null;
        }
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
