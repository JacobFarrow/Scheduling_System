using Byui.Schedule.BlazorWebApp.Services;
using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Template;

public partial class TemplateTrackingComponent : ComponentBase
{
    [Inject] private HeaderFooterService HeaderFooterService { get; set; } = default!;
    [Inject] private IWebHostEnvironment Env { get; set; } = default!;

    private string _trackingContent = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        // Do not load tracking content in development or staging environments
        _trackingContent = Env.IsProduction()
            ? await HeaderFooterService.GetTrackingContentAsync() ?? ""
            : "<!-- Tracking content is not loaded in staging environment -->";
    }
}
