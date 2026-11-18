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

// Create or update the database and make sure the Boss/Employee roles exist
using (IServiceScope scope = app.Services.CreateScope())
{
    ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await StartupRetry.RunAsync(async () =>
    {
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<AccountService>().EnsureRolesAsync();
    }, app.Logger);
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
