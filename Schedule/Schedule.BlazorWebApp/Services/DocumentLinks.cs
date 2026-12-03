using Microsoft.AspNetCore.DataProtection;

namespace Schedule.BlazorWebApp.Services;

/// <summary>
/// Private, expiring links for viewing HTML documents on Tasks cards.
///
/// A document runs walled off from the app, so the browser doesn't send the viewer's sign-in with its requests,
/// including for the pictures it shows. Instead, someone who may see the card gets a link with a code in it that
/// only this app can make, and that stops working after <see cref="Lifetime"/>. The link opens that one document
/// and the files on its card, nothing else.
/// </summary>
public class DocumentLinks(IDataProtectionProvider protection)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);

    private readonly ITimeLimitedDataProtector _protector =
        protection.CreateProtector("Schedule.TaskDocuments.v1").ToTimeLimitedDataProtector();

    // A separate key for Docs versions, so a card document's code can never open a Docs version or the other way round
    private readonly ITimeLimitedDataProtector _docsProtector =
        protection.CreateProtector("Schedule.Docs.v1").ToTimeLimitedDataProtector();

    /// <summary>A Docs version's address, e.g. "docs/view/CfDJ8.../Install%20guide.html".</summary>
    public string UrlForDocVersion(int versionId, string fileName) =>
        $"docs/view/{_docsProtector.Protect(versionId.ToString(), Lifetime)}/{Uri.EscapeDataString(fileName)}";

    /// <summary>Which Docs version a link's code is for, or null if it's wrong or has expired.</summary>
    public int? ReadDocVersion(string code)
    {
        try
        {
            return int.TryParse(_docsProtector.Unprotect(code), out int id) ? id : null;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    /// <summary>The document's address, e.g. "tasks/docs/CfDJ8.../Install%20guide.html".</summary>
    public string UrlFor(int attachmentId, string fileName) =>
        $"tasks/docs/{_protector.Protect(attachmentId.ToString(), Lifetime)}/{Uri.EscapeDataString(fileName)}";

    /// <summary>Which document a link's code is for, or null if it's wrong or has expired.</summary>
    public int? Read(string code)
    {
        try
        {
            return int.TryParse(_protector.Unprotect(code), out int id) ? id : null;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null; // made up, changed or expired
        }
    }
}
