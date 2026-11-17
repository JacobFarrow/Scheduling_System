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
    }
}
