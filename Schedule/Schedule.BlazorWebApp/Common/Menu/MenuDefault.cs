namespace Byui.Schedule.BlazorWebApp.Common.Menu;

/// <summary>
/// The site menu. Items with a RequiredPolicy only show for people who meet that policy.
/// </summary>
public static class MenuDefault
{
    public static List<MenuItem> GetDefaultMenu() =>
    [
        new() { Title = "Home", Url = "/" },
        // Coworkers only: bosses don't keep a schedule
        new() { Title = "My Schedule", Url = "my-schedule", RequiredPolicy = Security.Policies.Worker },
        new() { Title = "Team", Url = "team", RequiredPolicy = Security.Policies.Staff },
        new() { Title = "Reports", Url = "reports", RequiredPolicy = Security.Policies.Boss },
    ];
}
