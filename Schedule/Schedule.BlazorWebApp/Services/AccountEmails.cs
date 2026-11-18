using System.Net;
using Schedule.BlazorWebApp.Common;

namespace Schedule.BlazorWebApp.Services;

/// <summary>
/// The emails people get about their account. Everything put into them is HTML-encoded, so names can't
/// change how the email looks.
/// </summary>
public class AccountEmails(IEmailSender sender, Settings settings)
{
    public bool IsConfigured => sender.IsConfigured;

    /// <summary>A supervisor added someone new: the site's address, their email and temporary password.</summary>
    public Task<bool> SendNewAccountAsync(string name, string email, string groupName, string tempPassword, string siteUrl)
    {
        string signIn = SignInUrl(siteUrl);
        string subject = $"Your {settings.AppTitle} account";

        string html = Layout(
            $"""
            <p>Hi {E(FirstName(name))},</p>
            <p>You've been added to <b>{E(groupName)}</b> on {E(settings.AppTitle)}, where you can enter your hours
               and see your team's schedule.</p>
            <table style="margin:18px 0;border-collapse:collapse">
              <tr><td style="padding:4px 14px 4px 0;color:#64748b">Sign in at</td><td><a href="{E(signIn)}">{E(signIn)}</a></td></tr>
              <tr><td style="padding:4px 14px 4px 0;color:#64748b">Email</td><td><b>{E(email)}</b></td></tr>
              <tr><td style="padding:4px 14px 4px 0;color:#64748b">Temporary password</td>
                  <td><b style="font-family:Consolas,monospace;font-size:16px;letter-spacing:1px">{E(tempPassword)}</b></td></tr>
            </table>
            <p>When you first sign in, you'll be asked to choose your own password.</p>
            <p style="margin:24px 0"><a href="{E(signIn)}" style="background:#006eb6;color:#fff;padding:10px 18px;border-radius:8px;text-decoration:none;font-weight:600">Sign in</a></p>
            """);

        string text =
            $"""
            Hi {FirstName(name)},

            You've been added to {groupName} on {settings.AppTitle}, where you can enter your hours and see your team's schedule.

            Sign in at: {signIn}
            Email: {email}
            Temporary password: {tempPassword}

            When you first sign in, you'll be asked to choose your own password.
            """;

        return sender.SendAsync(email, name, subject, html, text);
    }

    /// <summary>A supervisor who already has an account was added to another group (no password needed).</summary>
    public Task<bool> SendAddedToGroupAsync(string name, string email, string groupName, string siteUrl)
    {
        string signIn = SignInUrl(siteUrl);
        string subject = $"You've been added to {groupName}";

        string html = Layout(
            $"""
            <p>Hi {E(FirstName(name))},</p>
            <p>You've been added to <b>{E(groupName)}</b> on {E(settings.AppTitle)}. Sign in with your usual email and
               password, then pick <b>{E(groupName)}</b> from the group menu at the top.</p>
            <p style="margin:24px 0"><a href="{E(signIn)}" style="background:#006eb6;color:#fff;padding:10px 18px;border-radius:8px;text-decoration:none;font-weight:600">Sign in</a></p>
            """);

        string text =
            $"""
            Hi {FirstName(name)},

            You've been added to {groupName} on {settings.AppTitle}. Sign in with your usual email and password at
            {signIn}, then pick {groupName} from the group menu at the top.
            """;

        return sender.SendAsync(email, name, subject, html, text);
    }

    /// <summary>Someone pressed "Forgot password?": a link to choose a new one (it works once, for 2 hours).</summary>
    public Task<bool> SendPasswordResetAsync(string name, string email, string resetUrl)
    {
        string subject = $"Reset your {settings.AppTitle} password";

        string html = Layout(
            $"""
            <p>Hi {E(FirstName(name))},</p>
            <p>Someone asked to reset the password for your {E(settings.AppTitle)} account (<b>{E(email)}</b>).
               Press the button to choose a new one. The link works once, for the next 2 hours.</p>
            <p style="margin:24px 0"><a href="{E(resetUrl)}" style="background:#006eb6;color:#fff;padding:10px 18px;border-radius:8px;text-decoration:none;font-weight:600">Choose a new password</a></p>
            <p style="font-size:13px;color:#64748b">If the button doesn't work, copy this address into your browser:<br><a href="{E(resetUrl)}">{E(resetUrl)}</a></p>
            <p>If you didn't ask for this, you can ignore this email. Your password won't change.</p>
            """);

        string text =
            $"""
            Hi {FirstName(name)},

            Someone asked to reset the password for your {settings.AppTitle} account ({email}).
            Open this link to choose a new one. It works once, for the next 2 hours:

            {resetUrl}

            If you didn't ask for this, you can ignore this email. Your password won't change.
            """;

        return sender.SendAsync(email, name, subject, html, text);
    }

    // ---------- helpers ----------

    private static string SignInUrl(string siteUrl) => siteUrl.TrimEnd('/') + "/account/login";

    private static string E(string value) => WebUtility.HtmlEncode(value);

    private static string FirstName(string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;

    private string Layout(string body) =>
        $"""
        <div style="font-family:'Segoe UI',Arial,sans-serif;font-size:15px;line-height:1.5;color:#0f172a;max-width:560px">
          <div style="font-size:18px;font-weight:700;color:#006eb6;margin-bottom:16px">{E(settings.AppTitle)}</div>
          {body}
          <p style="margin-top:28px;font-size:12px;color:#94a3b8">This email was sent automatically. If you weren't expecting it, you can ignore it.</p>
        </div>
        """;
}
