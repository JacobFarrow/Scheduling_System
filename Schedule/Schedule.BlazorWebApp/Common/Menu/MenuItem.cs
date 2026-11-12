namespace Byui.Schedule.BlazorWebApp.Common.Menu;

public class MenuItem
{
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = "/";
    public bool IsActive { get; set; } = false;
    /// <summary>
    /// Used to reload the layout so that any javascript specific to that page will run
    /// </summary>
    public bool LoadEntirePage { get; set; } = false;
    /// <summary>
    /// The authorization policy required to view this menu item. If null or empty, the menu item is visible to all users.
    /// </summary>
    public string? RequiredPolicy { get; set; }
    public List<MenuItem>? Children { get; set; }
}
