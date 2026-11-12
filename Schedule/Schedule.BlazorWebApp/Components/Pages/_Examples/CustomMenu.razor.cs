using Byui.Schedule.BlazorWebApp.Common;
using Byui.Schedule.BlazorWebApp.Common.Menu;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Byui.Schedule.BlazorWebApp.Components.Pages._Examples;

public partial class CustomMenu : ComponentBase
{
    [Inject] private MenuState MenuState { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;

    protected override void OnInitialized()
    {
        // Set custom menu items
        MenuState.MenuItems =
        [
            new MenuItem { Title = "Home", Url = "" },
            new MenuItem
            {
                Title = "BYU-Idaho",
                Children =
                [
                    new MenuItem { Title = "Home Page", Url = "https://www.byui.edu" },
                    new MenuItem { Title = "Student Life", Url = "https://www.byui.edu/student-life" }
                ]
            },
            new MenuItem 
            { 
                Title = "Admin Only", 
                Url = "example-withaccess",
                RequiredPolicy = Security.Policies.ViewAdmin // Only users with ViewAdmin policy can see this
            }
        ];
    }
}