using System.Security.Claims;
using Byui.Extensions.Configuration.AzureAuthentication.Common;

namespace Byui.Schedule.BlazorWebApp.Common;

/// <summary>
/// Helper class for extracting information from claims collections
/// </summary>
public static class ClaimsHelper
{
    /// <summary>
    /// Extracts the user's name from claims, trying multiple claim types
    /// </summary>
    /// <param name="claims">Collection of claims to search</param>
    /// <returns>The user's name or empty string if not found</returns>
    public static string ExtractName(IEnumerable<Claim> claims)
    {
        var claimsList = claims.ToList();
        
        // Try different claim types for name
        string name = claimsList.FirstOrDefault(c => c.Type == ClaimTypes.Name)?.Value
            ?? claimsList.FirstOrDefault(c => c.Type == "name")?.Value 
            ?? claimsList.FirstOrDefault(c => c.Type == "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name")?.Value
            ?? "";

        // If no direct name claim, try to build from GivenName and Surname
        if (string.IsNullOrWhiteSpace(name))
        {
            string givenName = claimsList.FirstOrDefault(c => c.Type == ClaimTypes.GivenName)?.Value ?? "";
            string surname = claimsList.FirstOrDefault(c => c.Type == ClaimTypes.Surname)?.Value ?? "";
            name = $"{givenName} {surname}".Trim();
        }

        return name;
    }

    /// <summary>
    /// Extracts the user's I-number from claims
    /// </summary>
    /// <param name="claims">Collection of claims to search</param>
    /// <returns>The user's I-number or empty string if not found</returns>
    public static string ExtractInumber(IEnumerable<Claim> claims)
    {
        return claims.FirstOrDefault(c => c.Type == ByuiClaimTypes.Inumber)?.Value ?? "";
    }
}