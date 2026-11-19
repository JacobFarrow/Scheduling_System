using Schedule.BlazorWebApp.Services;
using Schedule.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Schedule.BlazorWebApp.Common;

/// <summary>What the database needs when the app starts: create or update its tables, and make sure the roles exist.</summary>
public static class DatabaseStartup
{
    public static async Task PrepareAsync(IServiceProvider services)
    {
        ApplicationDbContext db = services.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        await services.GetRequiredService<AccountService>().EnsureRolesAsync();
    }
}
