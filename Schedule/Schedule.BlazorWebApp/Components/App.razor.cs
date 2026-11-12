using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components;

public partial class App : ComponentBase
{
    [Inject] protected NavigationManager NavigationManager { get; set; } = default!;
    [Inject] protected IWebHostEnvironment Env { get; set; } = default!;

    private string _baseUrl = "";

    protected override Task OnInitializedAsync()
    {
        // Initialize the base URL for the application
        // For example, web.byui.edu/exampleapp/ then it would set it as /exampleapp/ as the root URL
        _baseUrl = NavigationManager.BaseUri;
        return Task.CompletedTask;
    }
}