using Byui.Schedule.BlazorWebApp.Services;
using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Template;

public partial class TemplateHeaderComponent : ComponentBase
{
    [Inject] private HeaderFooterService HeaderFooterService { get; set; } = default!;

    [Parameter]
    public bool ConstrainWidth { get; set; } = false;

    private string _headerContent = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        _headerContent = await HeaderFooterService.GetHeaderContentAsync(ConstrainWidth) ?? "No header content found!";
    }
}
