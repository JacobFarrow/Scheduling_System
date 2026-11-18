using Schedule.BlazorWebApp.Common;
using Schedule.BlazorWebApp.Components;
using Schedule.BlazorWebApp.Services;
using Schedule.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Serilog;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .CreateLogger();

builder.Host.UseSerilog();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options => options.DetailedErrors = builder.Environment.IsDevelopment());

builder.Services.AddHttpContextAccessor();
builder.Services.ConfigureWeb(builder.Configuration, builder.Environment);

WebApplication app = builder.Build();

// Create or update the database, make sure the Boss/Employee roles exist,
// and (on your own PC only) add sample data to an empty database.
using (IServiceScope scope = app.Services.CreateScope())
{
    ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    // Development only ("first-run" launch profile): wipe the database on every start,
    // so you can try the brand-new-install experience (Setup page) again and again
    if (app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("DevSeed:ResetDatabase"))
    {
        await db.Database.EnsureDeletedAsync();
    }

    await StartupRetry.RunAsync(async () =>
    {
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<AccountService>().EnsureRolesAsync();
    }, app.Logger);

    if (app.Environment.IsDevelopment())
    {
        await scope.ServiceProvider.GetRequiredService<DevDataSeeder>().SeedAsync();
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();
app.MapAccountEndpoints();
app.MapPhotoEndpoints();

app.Run();
