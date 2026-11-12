using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Entities.Enums;
using MudBlazor;
using DetailLine = Byui.Schedule.BlazorWebApp.Components.Dialogs.DetailsDialog.DetailLine;

namespace Byui.Schedule.BlazorWebApp.Components.Dialogs;

/// <summary>
/// Shows a read-only pop-up about a meeting (used on My Schedule and Team).
/// </summary>
public static class MeetingDetails
{
    public const string MeetingColor = "#F59E0B";

    public static async Task ShowAsync(IDialogService dialogs, Meeting m)
    {
        var lines = new List<DetailLine>
        {
            new(Icons.Material.Rounded.Event, m.Date.ToString("dddd, MMMM d")),
            new(Icons.Material.Rounded.Schedule, $"{m.StartTime:h:mm tt} – {m.EndTime:h:mm tt}")
        };
        if (!string.IsNullOrWhiteSpace(m.Location))
        {
            lines.Add(new(Icons.Material.Rounded.Place, m.Location));
        }
        if (!string.IsNullOrWhiteSpace(m.Description))
        {
            lines.Add(new(Icons.Material.Rounded.Notes, m.Description));
        }
        lines.Add(new(Icons.Material.Rounded.Groups,
            string.Join(", ", m.Attendees.Select(a => a.Employee?.Name).OfType<string>().OrderBy(n => n))));

        string title = m.Type == MeetingType.Event ? $"{m.Title} (event)" : m.Title;
        await ShowAsync(dialogs, title, MeetingColor, lines);
    }

    public static async Task ShowAsync(IDialogService dialogs, string title, string color, List<DetailLine> lines)
    {
        var parameters = new DialogParameters<DetailsDialog>
        {
            { d => d.Title, title },
            { d => d.Color, color },
            { d => d.Lines, lines }
        };
        await dialogs.ShowAsync<DetailsDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
    }
}
