using System.Security.Claims;
using Schedule.Core.Common;

namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// Tells the database who is signed in, so it can record who created or changed things.
/// Works both on interactive pages (via the circuit's user) and on plain pages like sign-in (via the request).
/// </summary>
public class CurrentUserService(UserClaimsPrincipal userClaimsPrincipal, IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    private ClaimsPrincipal? Principal => userClaimsPrincipal.ClaimsPrincipal ?? httpContextAccessor.HttpContext?.User;

    public string UserId => ClaimsHelper.UserId(Principal);

    public string Name => ClaimsHelper.DisplayName(Principal);
}
