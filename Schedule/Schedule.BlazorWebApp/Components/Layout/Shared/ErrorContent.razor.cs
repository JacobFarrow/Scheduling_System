using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Shared;

public partial class ErrorContent : ComponentBase
{
    [Inject] private IHostEnvironment HostEnvironment { get; set; } = default!;
    [Inject] private ILogger<ErrorContent> Logger { get; set; } = default!;

    [Parameter] public Exception Exception { get; set; } = default!;

    protected override void OnInitialized()
    {
        // Log the error when the component is initialized
        if (Exception != null)
        {
            Logger.LogError(Exception, "An unhandled exception occurred in the application");
        }
    }
}
