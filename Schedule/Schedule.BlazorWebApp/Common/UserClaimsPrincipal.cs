using System.Security.Claims;

namespace Byui.Schedule.BlazorWebApp.Common;

/// <summary>
/// Current user claims principal
/// </summary>
public class UserClaimsPrincipal
{
    public ClaimsPrincipal? ClaimsPrincipal { get; set; }
}
