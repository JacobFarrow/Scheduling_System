using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Byui.Schedule.BlazorWebApp.Components.Pages._Examples;

public partial class WithAccess : ComponentBase
{
    [Inject] private ILogger<WithAccess> Logger { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private Layout.Shared.AuthenticationInfoDisplay? _authDisplay;

    protected override void OnInitialized()
    {
        LogAdminPageInitialized(Logger, Navigation.Uri);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin page OnInitialized called. Current URL: {Url}")]
    static partial void LogAdminPageInitialized(ILogger logger, string url);
}
