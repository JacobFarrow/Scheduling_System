using Byui.Schedule.BlazorWebApp.Common.Menu;
using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Pages;

public partial class Home : ComponentBase
{
    [Inject] private MenuState MenuState { get; set; } = default!;

    protected override void OnInitialized()
    {
        // Reset back to the default menu whenever you navigate to this page
        MenuState.MenuItems = MenuDefault.GetDefaultMenu();
    }
}