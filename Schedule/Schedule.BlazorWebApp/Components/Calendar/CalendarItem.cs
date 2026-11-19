namespace Schedule.BlazorWebApp.Components.Calendar;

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

    /// <summary>Who is expected at a meeting: drawn as coloured bubbles and a striped edge, so you can see at a glance.</summary>
    public IReadOnlyList<CalendarPerson> People { get; init; } = [];

    /// <summary>Whose hours these are (shown on the hover card). Empty for meetings.</summary>
    public CalendarPerson? Owner { get; init; }

    /// <summary>Where a meeting is (shown on the hover card).</summary>
    public string? Location { get; init; }

    /// <summary>What kind of thing it is, for the hover card ("Meeting", "Event", "Repeats every week"...).</summary>
    public string? KindLabel { get; init; }

    /// <summary>Can it be dragged and resized?</summary>
    public bool Editable { get; init; } = true;

    /// <summary>Whatever the page needs to find the real record again (e.g. a ShiftOccurrence).</summary>
    public object? Tag { get; init; }

    public double Hours => (End - Start).TotalHours;
}

/// <summary>Someone on the calendar, in their own colour (with their photo, if they've added one).</summary>
public record CalendarPerson(string Name, string Initials, string Color, string? Photo = null)
{
    public static CalendarPerson From(Schedule.Core.Entities.Employee e) =>
        new(e.Name, Common.PersonStyle.Initials(e.Name), Common.PersonStyle.ColorFor(e), Common.PersonStyle.PhotoUrl(e));
}

public static class CalendarStyle
{
    /// <summary>
    /// The coloured edge of a meeting: one band per person expected, top to bottom (like Skylight's colour coding).
    /// Empty when nobody is listed, so the meeting keeps its normal amber edge.
    /// </summary>
    public static string Stripe(IReadOnlyList<CalendarPerson> people)
    {
        if (people.Count == 0)
        {
            return "";
        }

        double band = 100.0 / people.Count;
        IEnumerable<string> stops = people.Select((p, i) =>
            FormattableString.Invariant($"{p.Color} {i * band:0.##}% {(i + 1) * band:0.##}%"));
        return $"--stripe:linear-gradient(to bottom, {string.Join(", ", stops)});";
    }
}
