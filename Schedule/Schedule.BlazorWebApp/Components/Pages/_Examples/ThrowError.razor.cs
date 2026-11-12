using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Pages._Examples;

public partial class ThrowError : ComponentBase
{
    protected override Task OnInitializedAsync()
    {
        // Throw an exception to simulate an error
        throw new InvalidOperationException("This is a simulated error for testing purposes.");
    }
}
