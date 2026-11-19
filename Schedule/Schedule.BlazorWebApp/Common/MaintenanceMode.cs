using System.Net;
using System.Reflection;

namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// Shows the "Back soon" page (Maintenance/maintenance.html) instead of the app:
/// <list type="bullet">
///   <item>while maintenance is switched on: the Azure App Service setting <c>Maintenance__Enabled</c> = <c>true</c>
///         (optionally with <c>Maintenance__Message</c> and <c>Maintenance__Until</c>, e.g. "around 6 PM"), or</item>
///   <item>when the app can't reach its database at startup. It keeps trying in the background and comes back by itself.</item>
/// </list>
/// Also answers <c>/health</c> (200 when the site is working, 503 when not), which the page checks so it can send
/// people back to the site as soon as it's up, and shows a preview at <c>/maintenance</c>.
/// </summary>
public static class MaintenanceMode
{
    private static volatile bool _databaseDown;

    /// <summary>
    /// Adds the page at the very front of the app, ahead of sign-in checks and anything that needs the database.
    /// (A startup filter, because ASP.NET adds its own sign-in steps in front of anything added the normal way.)
    /// </summary>
    public static IServiceCollection AddMaintenancePage(this IServiceCollection services) =>
        services.AddTransient<IStartupFilter, FirstInLine>();

    private sealed class FirstInLine : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            Use(app, app.ApplicationServices.GetRequiredService<IConfiguration>());
            next(app);
        };
    }

    private static void Use(IApplicationBuilder app, IConfiguration config)
    {
        app.Use(async (context, next) =>
        {
            bool switchedOn = config.GetValue<bool>("Maintenance:Enabled");
            PathString path = context.Request.Path;

            if (path.Equals("/health", StringComparison.OrdinalIgnoreCase))
            {
                bool up = !switchedOn && !_databaseDown;
                context.Response.StatusCode = up ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
                context.Response.Headers.CacheControl = "no-store";
                await context.Response.WriteAsync(up ? "OK" : "Down for maintenance");
                return;
            }

            if (path.Equals("/maintenance", StringComparison.OrdinalIgnoreCase))
            {
                // A preview, so you can see the page any time (it doesn't check or redirect)
                await WritePageAsync(context, config, preview: true, StatusCodes.Status200OK);
                return;
            }

            if (switchedOn || _databaseDown)
            {
                context.Response.Headers.RetryAfter = "60";
                await WritePageAsync(context, config, preview: false, StatusCodes.Status503ServiceUnavailable);
                return;
            }

            await next();
        });
    }

    /// <summary>
    /// The database couldn't be reached at startup: show the maintenance page, and keep trying every 30 seconds.
    /// As soon as it works, the site comes back (and the page sends people back to it).
    /// </summary>
    public static void WaitForDatabase(IServiceProvider services, ILogger logger)
    {
        _databaseDown = true;
        _ = Task.Run(async () =>
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(30));
                try
                {
                    using IServiceScope scope = services.CreateScope();
                    await DatabaseStartup.PrepareAsync(scope.ServiceProvider);
                    _databaseDown = false;
                    logger.LogInformation("The database is reachable again, so the site is back up");
                    return;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Still can't reach the database; showing the maintenance page and trying again in 30s");
                }
            }
        });
    }

    // ---------- the page ----------

    private static readonly Lazy<string> Template = new(() =>
    {
        Assembly assembly = typeof(MaintenanceMode).Assembly;
        string name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("maintenance.html", StringComparison.Ordinal));
        using Stream stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    private static async Task WritePageAsync(HttpContext context, IConfiguration config, bool preview, int status)
    {
        string app = config["AppTitle"] is { Length: > 0 } title ? title : "Team Schedule";
        string? message = config["Maintenance:Message"];
        string? until = config["Maintenance:Until"];

        string heading, body;
        if (!preview && _databaseDown && !config.GetValue<bool>("Maintenance:Enabled"))
        {
            heading = "We'll be right back";
            body = "We can't reach our database right now, so we've paused the site while we sort it out. " +
                   "This page will take you back as soon as it's working again.";
        }
        else
        {
            heading = "We're rearranging the schedule";
            body = string.IsNullOrWhiteSpace(message)
                ? $"{app} is down for a little maintenance. Grab a coffee, and this page will take you back as soon as we're done."
                : message;
        }

        string html = Template.Value
            .Replace("{{MODE}}", preview ? "preview" : "live")
            .Replace("{{APP}}", E(app))
            .Replace("{{TITLE}}", E(heading))
            .Replace("{{MESSAGE}}", E(body))
            .Replace("{{WHEN_CLASS}}", string.IsNullOrWhiteSpace(until) ? "empty" : "")
            .Replace("{{WHEN}}", E(string.IsNullOrWhiteSpace(until) ? "" : $"Back {until.Trim()}"));

        context.Response.StatusCode = status;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsync(html);
    }

    private static string E(string value) => WebUtility.HtmlEncode(value);
}
