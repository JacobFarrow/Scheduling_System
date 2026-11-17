using Azure;
using Azure.Communication.Email;

namespace Schedule.BlazorWebApp.Services;

/// <summary>Sends emails from the app (e.g. a new account's sign-in details).</summary>
public interface IEmailSender
{
    /// <summary>True if email is set up on this site (otherwise nothing is sent).</summary>
    bool IsConfigured { get; }

    /// <summary>Sends one email. Returns false (and logs why) if it couldn't be sent; it never throws.</summary>
    Task<bool> SendAsync(string toEmail, string toName, string subject, string html, string plainText);
}

/// <summary>
/// Sends email through Azure Communication Services (paid from the Azure subscription, a tiny cost per email).
/// Needs two settings, set on the App Service (never in the code):
/// <list type="bullet">
/// <item><c>Email:ConnectionString</c>: the Communication Service's connection string</item>
/// <item><c>Email:SenderAddress</c>: the "from" address, e.g. DoNotReply@....azurecomm.net</item>
/// </list>
/// See docs/Hosting.md.
/// </summary>
public sealed class AzureEmailSender(EmailClient client, string senderAddress, ILogger<AzureEmailSender> logger) : IEmailSender
{
    public bool IsConfigured => true;

    public async Task<bool> SendAsync(string toEmail, string toName, string subject, string html, string plainText)
    {
        try
        {
            var message = new EmailMessage(
                senderAddress,
                new EmailRecipients([new EmailAddress(toEmail, toName)]),
                new EmailContent(subject) { Html = html, PlainText = plainText });

            // Hand it to Azure and carry on; Azure delivers it in the background
            await client.SendAsync(WaitUntil.Started, message);
            return true;
        }
        catch (Exception ex) when (ex is RequestFailedException or InvalidOperationException or ArgumentException)
        {
            logger.LogError(ex, "Couldn't send the email \"{Subject}\"", subject);
            return false;
        }
    }
}

/// <summary>Used when email isn't set up (e.g. on your own PC): nothing is sent, the app just says so.</summary>
public sealed class NoEmailSender(ILogger<NoEmailSender> logger) : IEmailSender
{
    public bool IsConfigured => false;

    public Task<bool> SendAsync(string toEmail, string toName, string subject, string html, string plainText)
    {
        logger.LogInformation("Email isn't set up, so \"{Subject}\" wasn't sent", subject);
        return Task.FromResult(false);
    }
}
