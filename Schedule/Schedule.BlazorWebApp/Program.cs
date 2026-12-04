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

// Create or update the database and make sure the Boss/Employee roles exist. This happens in the background, so the
// site answers straight away with the "Back soon" page until it's done.
MaintenanceMode.PrepareDatabaseInBackground(app.Services, app.Logger);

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
