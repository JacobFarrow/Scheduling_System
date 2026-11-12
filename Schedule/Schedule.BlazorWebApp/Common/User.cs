using System.Security.Claims;
using Byui.Extensions.Configuration.AzureAuthentication.Common;

namespace Byui.Schedule.BlazorWebApp.Common;

public class User
{
    public string INumber { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? GivenName { get; set; }
    public string? Surname { get; set; }
    public string? Email { get; set; }
    public List<string> Roles { get; set; } = [];

    public IEnumerable<Claim> ToClaims()
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, INumber),
            // Same claim type the real BYU-I login uses, so ClaimsHelper.ExtractInumber works when impersonating
            new(ByuiClaimTypes.Inumber, INumber),
            new(ClaimTypes.Name, Name ?? $"{GivenName} {Surname}")
        };
        if (!string.IsNullOrWhiteSpace(Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, Email));
        }
        claims.AddRange(Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        return claims;
    }
}