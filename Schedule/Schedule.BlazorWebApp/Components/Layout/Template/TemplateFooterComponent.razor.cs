using Byui.Schedule.BlazorWebApp.Services;
using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Template;

public partial class TemplateFooterComponent : ComponentBase
{
    [Inject] private HeaderFooterService HeaderFooterService { get; set; } = default!;

    private string _footerContent = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        _footerContent = await HeaderFooterService.GetFooterContentAsync() ?? "No footer content found!";
    }
}
