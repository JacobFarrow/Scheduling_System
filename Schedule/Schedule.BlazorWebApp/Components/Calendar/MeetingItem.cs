using Schedule.BlazorWebApp.Common;
using Schedule.Core.Entities;

namespace Schedule.BlazorWebApp.Components.Calendar;

/// <summary>Turns a meeting into a block for the calendar, list and month views (the same on every page).</summary>
public static class MeetingItem
{
    public static CalendarItem From(Meeting m) => new()
    {
        Key = $"meeting-{m.Id}",
        Date = m.Date,
        Start = m.StartTime,
        End = m.EndTime,
        Title = m.Title,
        ShortTitle = "Mtg",
        Kind = CalendarItemKind.Meeting,
        Editable = false,
        People = PeopleIn(m),
        Tag = m
    };

    /// <summary>Who is expected, in their own colours (people who have left the group aren't shown).</summary>
    public static List<CalendarPerson> PeopleIn(Meeting m) => m.Attendees
        .Select(a => a.Employee)
        .Where(e => e is { IsActive: true })
        .OrderBy(e => e.Name)
        .Select(e => new CalendarPerson(e.Name, PersonStyle.Initials(e.Name), PersonStyle.ColorFor(e)))
        .ToList();
}
