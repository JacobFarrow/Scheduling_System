using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Pages._Examples;

public partial class WithoutAccess : ComponentBase
{
    [Inject] private ILogger<WithoutAccess> Logger { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private Layout.Shared.AuthenticationInfoDisplay? _authDisplay;

    protected override void OnInitialized()
    {
        LogAccessDeniedPageInitialized(Logger, Navigation.Uri);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Access denied page OnInitialized called. Current URL: {Url}")]
    static partial void LogAccessDeniedPageInitialized(ILogger logger, string url);
}
