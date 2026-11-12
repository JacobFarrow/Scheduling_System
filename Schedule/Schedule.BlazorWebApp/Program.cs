using Byui.Schedule.BlazorWebApp.Common;
using Byui.Schedule.BlazorWebApp.Components;
using Byui.Extensions.Configuration.AzureTokenCredential;
using Byui.Schedule.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Serilog;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .CreateLogger();

builder.Host.UseSerilog();

string azureKeyVaultDnsName = builder.Configuration["Azure:KeyVaultDnsName"] ?? "";
string azureApplicationClientId = builder.Configuration["Azure:ClientId"] ?? "";

if (!string.IsNullOrEmpty(azureKeyVaultDnsName) && !string.IsNullOrEmpty(azureApplicationClientId))
{
    Azure.Core.TokenCredential credential = AzureTokenCredentialFactory.Create(azureApplicationClientId);
    builder.Configuration.AddAzureKeyVault(new Uri(azureKeyVaultDnsName), credential);
}

// Add services to the container.
builder.Services.AddRazorComponents(options => options.DetailedErrors = builder.Environment.IsDevelopment())
    .AddInteractiveServerComponents(options =>
    {
        options.DetailedErrors = builder.Environment.IsDevelopment();
    });

// https://learn.microsoft.com/en-us/aspnet/core/blazor/security/?view=aspnetcore-9.0&tabs=visual-studio
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();
// https://medium.com/@virendraparade01/understanding-app-mapcontrollers-in-net-core-web-api-1cd1a84b3c91
builder.Services.AddControllers();

builder.Services.ConfigureWeb(builder.Configuration, builder.Environment);

WebApplication app = builder.Build();

// On your own PC, create/update the local database automatically so you never have to run migrations by hand.
if (app.Environment.IsDevelopment())
{
    using IServiceScope scope = app.Services.CreateScope();
    ApplicationDbContext? db = scope.ServiceProvider.GetService<ApplicationDbContext>();
    db?.Database.Migrate();
}

app.UseAuthentication();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();

app.MapStaticAssets();
app.UseAuthorization();

// This allows the re-execution to /not-found to work without triggering antiforgery validation
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseAntiforgery();

// https://medium.com/@virendraparade01/understanding-app-mapcontrollers-in-net-core-web-api-1cd1a84b3c91
app.MapControllers();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();