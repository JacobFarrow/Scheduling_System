namespace Byui.Schedule.BlazorWebApp.Common.Menu;

/// <summary>
/// Create your default menu items here.
/// </summary>
public static class MenuDefault
{
    public static List<MenuItem> GetDefaultMenu() =>
    [
        new() {
            Title = "Home", Url="/"
        },
        new() {
            Title = "My Schedule", Url = "my-schedule",
            RequiredPolicy = Security.Policies.Staff // Only shows for coworkers and bosses
        },
        new() {
            Title = "Errors",
            Children =
            [
                new MenuItem { Title = "404", Url = "example-does-not-exist" },
                new MenuItem { Title = "500", Url = "example-throwerror" }
            ]
        },
        new() {
            Title = "Features",
            Children =
            [
                new MenuItem { Title = "Full Width - Including Menu", Url = "example-full-width-menu" },
                new MenuItem { Title = "Custom Menu", Url = "example-custom-menu" },
            ]
        },
        new() {
                Title = "Administration",
                RequiredPolicy = Security.Policies.ViewAdmin, // This parent menu will only show if user has ViewAdmin policy
                Children =
                [
                    new MenuItem { Title = "Authorized", Url = "example-withaccess" },
                    new MenuItem { Title = "Unauthorized", Url = "example-withoutaccess" },
                    new MenuItem { Title = "Unauthorized hidden", Url = "example-withoutaccess", RequiredPolicy = Security.Policies.NotAuthorized }
                ]
            }
    ];
}
