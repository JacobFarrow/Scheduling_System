using Byui.Schedule.BlazorWebApp.Common.Menu;
using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Shared;

public partial class Unauthorized : ComponentBase
{
    [Inject] private MenuState MenuState { get; set; } = default!;

    private AuthenticationInfoDisplay? _authDisplay;

    protected override void OnInitialized()
    {
        MenuState.MenuItems =
        [
            new MenuItem { Title = "Home", Url = "" }
        ];
    }
}