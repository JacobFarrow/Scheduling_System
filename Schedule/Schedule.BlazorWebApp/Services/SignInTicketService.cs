using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace Schedule.BlazorWebApp.Services;

/// <summary>
/// Hands a successful sign-in from a live (interactive) page over to a normal page load.
/// <para>
/// Live pages can't set the login cookie themselves. So after a page has checked the password, it asks for a
/// one-time "ticket" here and reloads to <c>account/complete-login?ticket=…</c>, which swaps the ticket for the
/// cookie. A ticket works once only, expires after a minute, and is kept in the server's memory (never stored).
/// </para>
/// </summary>
public class SignInTicketService(IMemoryCache cache)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    public record Ticket(string UserId, bool RememberMe);

    public string Create(string userId, bool rememberMe)
    {
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        cache.Set(Key(token), new Ticket(userId, rememberMe), Lifetime);
        return token;
    }

    /// <summary>Returns the ticket and deletes it, so it can't be used twice. Null if missing or expired.</summary>
    public Ticket? Redeem(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !cache.TryGetValue(Key(token), out Ticket? ticket))
        {
            return null;
        }

        cache.Remove(Key(token));
        return ticket;
    }

    private static string Key(string token) => $"signin-ticket:{token}";
}
