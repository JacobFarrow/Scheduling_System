using Byui.Schedule.BlazorWebApp.Services;
using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Template;

public partial class TemplateHeadComponent : ComponentBase
{
    [Inject] private HeaderFooterService HeaderFooterService { get; set; } = default!;
    [Inject] private ApplicationService ApplicationService { get; set; } = default!;
    [Inject] private IWebHostEnvironment Env { get; set; } = default!;

    private string _headMeta = string.Empty;
    private string _head = string.Empty;
    private string _title = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        _title = ApplicationService.GetTitle();
        _headMeta = await HeaderFooterService.GetHeadMetaContentAsync() ?? "No HeadMeta content found!";
        _head = await HeaderFooterService.GetHeadContentAsync() ?? "No header content found!";
    }
}
