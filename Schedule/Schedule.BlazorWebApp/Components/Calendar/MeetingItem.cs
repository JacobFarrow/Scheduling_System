using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;

namespace Schedule.BlazorWebApp.Components.Calendar;

/// <summary>Turns meetings and hours into blocks for the calendar, list and month views (the same on every page).</summary>
public static class MeetingItem
{
    public static CalendarItem From(Meeting m) => new()
    {
        Key = $"meeting-{m.Id}",
        Date = m.Date,
        Start = m.StartTime,
        End = m.EndTime,
        Title = m.Title,
        ShortTitle = m.Type == MeetingType.Event ? "Evt" : "Mtg",
        Kind = CalendarItemKind.Meeting,
        KindLabel = m.Type == MeetingType.Event ? "Event" : "Meeting",
        Location = string.IsNullOrWhiteSpace(m.Location) ? null : m.Location,
        Editable = false,
        People = PeopleIn(m),
        Tag = m
    };

    /// <summary>Who is expected, in their own colours (people who have left the group aren't shown).</summary>
    public static List<CalendarPerson> PeopleIn(Meeting m) => m.Attendees
        .Select(a => a.Employee)
        .Where(e => e is { IsActive: true })
        .OrderBy(e => e.Name)
        .Select(CalendarPerson.From)
        .ToList();

    /// <summary>
    /// Someone's hours as a block. On the Team page the block shows their name in their colour
    /// (<paramref name="inTheirColour"/>); on My Schedule it's the usual blue or purple.
    /// </summary>
    public static CalendarItem Shift(ShiftOccurrence s, Employee person, bool inTheirColour, bool editable,
        DayReportInfo? dayReport = null, IReadOnlyList<string>? workingOn = null) => new()
    {
        Key = $"shift-{s.ShiftId}-{s.Date:yyyyMMdd}",
        Date = s.Date,
        Start = s.StartTime,
        End = s.EndTime,
        Title = inTheirColour ? Common.PersonStyle.FirstName(person.Name) : null,
        ShortTitle = inTheirColour ? Common.PersonStyle.Initials(person.Name) : null,
        Kind = s.IsRecurring ? CalendarItemKind.RecurringShift : CalendarItemKind.Shift,
        KindLabel = s.IsRecurring ? $"Working · repeats every {s.Date.DayOfWeek}" : "Working",
        Color = inTheirColour ? Common.PersonStyle.ColorFor(person) : null,
        Owner = CalendarPerson.From(person),
        DayReport = dayReport,
        WorkingOn = workingOn ?? [],
        Editable = editable,
        Tag = s
    };
}
