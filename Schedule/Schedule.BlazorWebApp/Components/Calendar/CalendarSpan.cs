using Schedule.BlazorWebApp.Common;
using Schedule.Core.Services;

namespace Schedule.BlazorWebApp.Components.Calendar;

/// <summary>How much the My Schedule and Team pages show at once.</summary>
public enum CalendarSpan
{
    Day,
    Week,
    Month
}

/// <summary>
/// The dates behind the Day / Week / Month switch. Each page keeps one "anchor" date: the day (day view),
/// the Monday (week view) or the 1st (month view) being shown.
/// </summary>
public static class SpanDates
{
    /// <summary>Snaps a date to what that view starts on. Weekends move on to the Monday in the day view.</summary>
    public static DateOnly Anchor(CalendarSpan span, DateOnly date) => span switch
    {
        CalendarSpan.Day => NextWorkDay(date),
        CalendarSpan.Week => ScheduleService.WeekStartOf(date),
        _ => new DateOnly(date.Year, date.Month, 1)
    };

    /// <summary>The first and last day shown.</summary>
    public static (DateOnly From, DateOnly To) RangeOf(CalendarSpan span, DateOnly anchor) => span switch
    {
        CalendarSpan.Day => (anchor, anchor),
        CalendarSpan.Week => (anchor, WorkWeek.LastDay(anchor)),
        _ => MonthCalendar.RangeOf(anchor)
    };

    /// <summary>The previous (-1) or next (+1) day, week or month. Days skip the weekend.</summary>
    public static DateOnly Move(CalendarSpan span, DateOnly anchor, int steps) => span switch
    {
        CalendarSpan.Day => steps > 0 ? NextWorkDay(anchor.AddDays(1)) : PreviousWorkDay(anchor.AddDays(-1)),
        CalendarSpan.Week => anchor.AddDays(7 * steps),
        _ => anchor.AddMonths(steps)
    };

    /// <summary>Whether today is in what's shown (the Today button is greyed out if so).</summary>
    public static bool ShowsToday(CalendarSpan span, DateOnly anchor, DateOnly today) =>
        span == CalendarSpan.Month
            ? anchor.Year == today.Year && anchor.Month == today.Month
            : anchor == Anchor(span, today);

    /// <summary>The title above the calendar, like "Thursday, November 19", "November 16 – 20, 2026" or "November 2026".</summary>
    public static string Label(CalendarSpan span, DateOnly anchor)
    {
        switch (span)
        {
            case CalendarSpan.Day:
                return anchor.ToString("dddd, MMMM d, yyyy");
            case CalendarSpan.Month:
                return anchor.ToString("MMMM yyyy");
            default:
                DateOnly end = WorkWeek.LastDay(anchor);
                return anchor.Month == end.Month
                    ? $"{anchor:MMMM d} – {end.Day}, {end.Year}"
                    : $"{anchor:MMM d} – {end:MMM d}, {end.Year}";
        }
    }

    /// <summary>Words for "this week" in totals, like "h this month".</summary>
    public static string Noun(CalendarSpan span) => span switch
    {
        CalendarSpan.Day => "day",
        CalendarSpan.Week => "week",
        _ => "month"
    };

    /// <summary>For the arrows' labels, like "Previous week".</summary>
    public static string Unit(CalendarSpan span) => Noun(span);

    private static DateOnly NextWorkDay(DateOnly date)
    {
        while (!WorkWeek.IsWorkDay(date))
        {
            date = date.AddDays(1);
        }
        return date;
    }

    private static DateOnly PreviousWorkDay(DateOnly date)
    {
        while (!WorkWeek.IsWorkDay(date))
        {
            date = date.AddDays(-1);
        }
        return date;
    }
}
