using Schedule.Core.Services;

namespace Schedule.BlazorWebApp.Components.Calendar;

public enum DayMarkerKind
{
    Holiday,
    Birthday
}

/// <summary>Something special about a day, shown under its date: a holiday or important day, or someone's birthday.</summary>
public record DayMarker(DateOnly Date, string Text, DayMarkerKind Kind, string? Color = null)
{
    /// <summary>Holidays first, then birthdays, for the days in view.</summary>
    public static List<DayMarker> Build(IEnumerable<SpecialDay> holidays, IEnumerable<BirthdayOn> birthdays) =>
        holidays.Select(h => new DayMarker(h.Date, h.Name, DayMarkerKind.Holiday))
            .Concat(birthdays.Select(b => new DayMarker(b.Date, $"{Common.PersonStyle.FirstName(b.Person.Name)}'s birthday",
                DayMarkerKind.Birthday, Common.PersonStyle.ColorFor(b.Person))))
            .ToList();
}
