using Byui.Schedule.Core.Common;
using System.Security.Claims;

namespace Byui.Schedule.BlazorWebApp.Common;

/// <summary>
/// Service for getting current user information
/// </summary>
public class CurrentUserService(UserClaimsPrincipal userClaimsPrincipal) : ICurrentUserService
{
    public string Inumber => ExtractInumber();
    public string Name => ExtractName();

    private string ExtractInumber()
    {
        ClaimsPrincipal? principal = userClaimsPrincipal.ClaimsPrincipal;
        return principal?.Identity?.IsAuthenticated == true 
            ? ClaimsHelper.ExtractInumber(principal.Claims) 
            : string.Empty;
    }

    private string ExtractName()
    {
        ClaimsPrincipal? principal = userClaimsPrincipal.ClaimsPrincipal;

        return principal?.Identity?.IsAuthenticated == true
            ? ClaimsHelper.ExtractName(principal.Claims)
            : string.Empty;
    }
}