namespace Byui.Schedule.BlazorWebApp.Common.Menu;

/// <summary>
/// Used to manage the state of the menu items in the application.
/// Chose this way over a component because we can customize the menu items
/// reading from the database, or even changing menu items based on user roles
/// or if logged in or not.
/// </summary>
public class MenuState
{
    public event Action? OnChange;

    private List<MenuItem> _menuItems = [];
    public List<MenuItem> MenuItems
    {
        get => _menuItems;
        set
        {
            _menuItems = value;
            NotifyStateChanged();
        }
    }

    private void NotifyStateChanged() => OnChange?.Invoke();
}
