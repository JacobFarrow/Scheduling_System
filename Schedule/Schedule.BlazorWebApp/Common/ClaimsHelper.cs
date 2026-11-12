using System.Security.Claims;

namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// Reads details about the signed-in person from their login.
/// </summary>
public static class ClaimsHelper
{
    /// <summary>Claim holding the person's display name (added at sign-in by AppUserClaimsPrincipalFactory).</summary>
    public const string DisplayNameClaim = "display_name";

    /// <summary>The signed-in account's id, or empty if nobody is signed in.</summary>
    public static string UserId(ClaimsPrincipal? user) =>
        user?.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "" : "";

    /// <summary>The person's name (falls back to their email).</summary>
    public static string DisplayName(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return "";
        }

        string? name = user.FindFirstValue(DisplayNameClaim);
        return string.IsNullOrWhiteSpace(name) ? user.Identity.Name ?? "" : name;
    }

    public static string FirstName(ClaimsPrincipal? user)
    {
        string name = DisplayName(user);
        return string.IsNullOrWhiteSpace(name) ? "there" : name.Split(' ')[0];
    }
}
