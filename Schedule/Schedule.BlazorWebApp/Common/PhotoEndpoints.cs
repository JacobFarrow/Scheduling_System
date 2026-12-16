using Schedule.BlazorWebApp.Services;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Schedule.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// Serves profile photos at /photos/{person id}. You can only see photos of people in your own groups.
/// </summary>
public static class PhotoEndpoints
{
    public static void MapPhotoEndpoints(this WebApplication app)
    {
        app.MapGet("/photos/{employeeId:int}", async (
            int employeeId,
            HttpContext http,
            IApplicationDbContextFactory dbFactory,
            UserManager<AppUser> users) =>
        {
            string viewerId = ClaimsHelper.UserId(http.User);
            await using IApplicationDbContext db = dbFactory.Create();

            Employee? person = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == employeeId);
            bool allowed = person != null &&
                           (person.UserId == viewerId ||
                            await db.Employees.AnyAsync(e => e.UserId == viewerId && e.IsActive && e.GroupId == person.GroupId));
            if (!allowed)
            {
                return Results.NotFound();
            }

            AppUser? owner = await users.FindByIdAsync(person!.UserId);
            if (owner?.Photo == null)
            {
                return Results.NotFound();
            }

            // The address changes whenever the photo does (?v=...), so browsers can keep it for a long time
            http.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(owner.Photo, "image/jpeg");
        }).RequireAuthorization();

        // Pictures added to Tasks cards, at /tasks/files/{id}: only for people in that card's group
        app.MapGet("/tasks/files/{attachmentId:int}", async (
            int attachmentId,
            HttpContext http,
            IApplicationDbContextFactory dbFactory,
            Schedule.Core.Services.TaskService tasks) =>
        {
            string viewerId = ClaimsHelper.UserId(http.User);
            List<int> groups;
            await using (IApplicationDbContext db = dbFactory.Create())
            {
                groups = await db.Employees.Where(e => e.UserId == viewerId && e.IsActive).Select(e => e.GroupId).ToListAsync();
            }

            var file = await tasks.GetFileAsync(attachmentId, groups);
            if (file == null)
            {
                return Results.NotFound();
            }

            // A file never changes once added (it's removed and added again instead), so browsers can keep it
            http.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            var (data, type, name) = file.Value;

            if (type == "text/html" && http.Request.Query.ContainsKey("download"))
            {
                return Results.File(data, type, fileDownloadName: name);
            }
            if (type == "text/html")
            {
                return WalledOffPage(http, data);
            }

            // Pictures show in the browser; anything else downloads (so nothing uploaded runs as a page on this site)
            return type.StartsWith("image/")
                ? Results.File(data, type)
                : Results.File(data, type, fileDownloadName: name);
        }).RequireAuthorization();

        // HTML documents in the viewer, at /tasks/docs/{private code}/{file name}. The code comes from DocumentLinks
        // (only given to people who can see the card, and it expires), because the walled-off page can't use the
        // viewer's sign-in. Anything the page points at next to itself ("documentation-assets/step-1.png") is looked up
        // among the files on the same card.
        app.MapGet("/tasks/docs/{code}/{**path}", async (
            string code,
            string? path,
            HttpContext http,
            DocumentLinks links,
            Schedule.Core.Services.TaskService tasks) =>
        {
            if (links.Read(code) is not int documentId)
            {
                return Results.Text("This link has expired. Open the document again from its card.", statusCode: 404);
            }

            var doc = await tasks.GetDocumentWithPicturesAsync(documentId);
            if (doc == null)
            {
                return Results.NotFound();
            }

            string wanted = Uri.UnescapeDataString(path ?? "");
            if (wanted.Length == 0 || string.Equals(wanted, doc.Value.Name, StringComparison.OrdinalIgnoreCase))
            {
                return WalledOffPage(http, ForFeedback(http, doc.Value.Data));
            }

            var file = await tasks.GetDocumentFileAsync(documentId, wanted);
            if (file == null)
            {
                return Results.NotFound();
            }
            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.CacheControl = "private, max-age=3600";
            return Results.File(file.Value.Data, file.Value.ContentType);
        });

        // A version of a file in Docs, at /docs/view/{private code}/{file name}. HTML pages (with the pictures next to them
        // put in) and text run walled off from the app; pictures and PDFs show in the browser; anything else downloads.
        // ?download=1 always saves it.
        app.MapGet("/docs/view/{code}/{**path}", async (
            string code,
            HttpContext http,
            DocumentLinks links,
            Schedule.Core.Services.DocService docs) =>
        {
            if (links.ReadDocVersion(code) is not int versionId)
            {
                return Results.Text("This link has expired. Open the file again from Docs.", statusCode: 404);
            }
            var file = await docs.GetVersionFileAsync(versionId);
            if (file == null)
            {
                return Results.NotFound();
            }
            var (data, name, type) = file.Value;
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            if (http.Request.Query.ContainsKey("download"))
            {
                return Results.File(data, type, fileDownloadName: name);
            }
            if (type == "text/html")
            {
                return WalledOffPage(http, ForFeedback(http, data));
            }
            if (type.StartsWith("text/") || type == "application/json")
            {
                if (http.Request.Query.ContainsKey("review"))
                {
                    return WalledOffPage(http, ForFeedback(http, TextAsPage(data)));
                }
                return WalledOffPage(http, data, "text/plain; charset=utf-8");
            }
            if (type.StartsWith("image/") || type == "application/pdf")
            {
                return Results.File(data, type);
            }
            return Results.File(data, type, fileDownloadName: name);
        });
    }

    /// <summary>
    /// An HTML document, with its own CSS and JavaScript working, but walled off from the app: "sandbox" makes the browser
    /// treat the page as coming from nowhere, so its script can't read the app, use the viewer's sign-in, or reach anything
    /// else on this site. Only the app itself may show it in a frame.
    /// </summary>
    /// <summary>
    /// With ?review=1, the page with the app's feedback script added at the end (it lets people highlight words and
    /// shows the highlights; it talks to the app only by messages, and the page stays walled off). Otherwise unchanged.
    /// </summary>
    private static string? _frameScript;

    private static byte[] ForFeedback(HttpContext http, byte[] html)
    {
        if (!http.Request.Query.ContainsKey("review"))
        {
            return html;
        }
        // Put in the page itself rather than linked: browser ad blockers stop some script addresses, and this way the
        // walled-off page doesn't have to fetch anything from the app
        _frameScript ??= System.IO.File.ReadAllText(System.IO.Path.Combine(
            http.RequestServices.GetRequiredService<IWebHostEnvironment>().WebRootPath, "js", "doc-review-frame.js"));
        string script = $"<script>{_frameScript}</script>";
        string page = System.Text.Encoding.UTF8.GetString(html);
        int end = page.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        page = end >= 0 ? page.Insert(end, script) : page + script;
        return System.Text.Encoding.UTF8.GetBytes(page);
    }

    /// <summary>A text file as a simple page (the text as it is, nothing in it run), so feedback can highlight it.</summary>
    private static byte[] TextAsPage(byte[] text) => System.Text.Encoding.UTF8.GetBytes(
        "<!doctype html><html><head><meta charset=\"utf-8\"></head><body style=\"margin:0\">" +
        "<pre style=\"margin:0;padding:20px 24px;white-space:pre-wrap;word-wrap:break-word;font:14px/1.6 ui-monospace,Consolas,monospace;color:#1f2937\">" +
        System.Net.WebUtility.HtmlEncode(System.Text.Encoding.UTF8.GetString(text)) + "</pre></body></html>");

    private static IResult WalledOffPage(HttpContext http, byte[] data, string contentType = "text/html")
    {
        http.Response.Headers.ContentSecurityPolicy =
            "sandbox allow-scripts allow-forms allow-modals allow-popups allow-popups-to-escape-sandbox allow-downloads; " +
            // (not 'self': a sandboxed page has no origin of its own, so 'self' would match nothing)
            $"frame-ancestors https://{http.Request.Host} http://{http.Request.Host}";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        // Always fetched fresh, so these safety rules can never come from an old saved copy
        http.Response.Headers.CacheControl = "no-store";
        return Results.File(data, contentType);
    }
}
