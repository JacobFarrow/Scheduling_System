namespace Byui.Schedule.BlazorWebApp.Components.Calendar;

public enum CalendarItemKind
{
    Shift,
    RecurringShift,
    Meeting
}

/// <summary>
/// Something drawn on the <see cref="WeekCalendar"/> grid: a block from <see cref="Start"/> to <see cref="End"/> on <see cref="Date"/>.
/// </summary>
public class CalendarItem
{
    /// <summary>Unique on the calendar (e.g. "shift-12-2026-11-16").</summary>
    public required string Key { get; init; }

    public required DateOnly Date { get; init; }
    public required TimeOnly Start { get; init; }
    public required TimeOnly End { get; init; }

    public string? Title { get; init; }

    /// <summary>Very short label (e.g. initials) used when the block is squeezed next to others.</summary>
    public string? ShortTitle { get; init; }
    public CalendarItemKind Kind { get; init; } = CalendarItemKind.Shift;

    /// <summary>Optional colour (e.g. "#0EA5E9") to override the kind's colour, e.g. one colour per person.</summary>
    public string? Color { get; init; }

    /// <summary>Can it be dragged and resized?</summary>
    public bool Editable { get; init; } = true;

    /// <summary>Whatever the page needs to find the real record again (e.g. a ShiftOccurrence).</summary>
    public object? Tag { get; init; }

    public double Hours => (End - Start).TotalHours;
}
