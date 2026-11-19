using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using MudBlazor;

namespace Schedule.BlazorWebApp.Services;

/// <summary>
/// Lets the banner at the top of the page know when an announcement was added, changed or deleted on the Home page,
/// so it updates straight away. One per open browser tab.
/// </summary>
public class AnnouncementNotifier
{
    public event Action? Changed;

    public void NotifyChanged() => Changed?.Invoke();
}

/// <summary>How each kind of announcement looks: its colour, icon and the words for its dates.</summary>
public static class AnnouncementLook
{
    public static string CssClass(AnnouncementKind kind) => kind switch
    {
        AnnouncementKind.Important => "important",
        AnnouncementKind.Event => "event",
        _ => "info"
    };

    public static string Icon(AnnouncementKind kind) => kind switch
    {
        AnnouncementKind.Important => Icons.Material.Rounded.WarningAmber,
        AnnouncementKind.Event => Icons.Material.Rounded.Celebration,
        _ => Icons.Material.Rounded.Campaign
    };

    public static string Name(AnnouncementKind kind) => kind switch
    {
        AnnouncementKind.Important => "Important",
        AnnouncementKind.Event => "Event",
        _ => "Notice"
    };

    /// <summary>Like "Today only", "Until Friday", "Mon, Dec 1" or "Dec 1 – 5".</summary>
    public static string When(Announcement a, DateOnly today)
    {
        if (a.StartsOn <= today)
        {
            if (a.EndsOn == today)
            {
                return "Today only";
            }
            return a.EndsOn.DayNumber - today.DayNumber < 7
                ? $"Until {a.EndsOn:dddd}"
                : $"Until {a.EndsOn:MMM d}";
        }

        if (a.StartsOn == a.EndsOn)
        {
            return a.StartsOn.ToString("ddd, MMM d");
        }
        return a.StartsOn.Month == a.EndsOn.Month
            ? $"{a.StartsOn:MMM d} – {a.EndsOn.Day}"
            : $"{a.StartsOn:MMM d} – {a.EndsOn:MMM d}";
    }
}
