using Schedule.BlazorWebApp.Services;
using Schedule.Core.Services;
using Schedule.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Schedule.BlazorWebApp.Common;

/// <summary>What the database needs when the app starts: create or update its tables, and make sure the roles exist.</summary>
public static class DatabaseStartup
{
    public static async Task PrepareAsync(IServiceProvider services)
    {
        ApplicationDbContext db = services.GetRequiredService<ApplicationDbContext>();
        List<string> pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        await db.Database.MigrateAsync();
        await services.GetRequiredService<AccountService>().EnsureRolesAsync();

        // Once, with the update that marks it: the files already on cards go into Docs
        if (pending.Any(m => m.EndsWith("_CopyCardFilesToDocs")))
        {
            int copied = await services.GetRequiredService<DocService>().CopyExistingCardFilesAsync();
            services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DatabaseStartup))
                .LogInformation("Copied {Count} files already on cards into Docs", copied);
        }
    }
}
