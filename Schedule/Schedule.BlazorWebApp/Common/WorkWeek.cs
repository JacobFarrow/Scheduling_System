namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// The team's working week and day: Monday to Friday, and the calendar shows 7:30 AM to 5:30 PM
/// (work is 8 to 5, with a little room either side). Change these to change every page at once.
/// </summary>
public static class WorkWeek
{
    /// <summary>Days shown each week, starting on Monday (5 = Monday to Friday).</summary>
    public const int Days = 5;

    /// <summary>The calendar starts here...</summary>
    public static readonly TimeOnly DayStart = new(7, 30);

    /// <summary>...and ends here. Anything earlier or later stretches the calendar to fit it.</summary>
    public static readonly TimeOnly DayEnd = new(17, 30);

    /// <summary>The working days of the week that starts on <paramref name="weekStart"/> (a Monday).</summary>
    public static IEnumerable<DateOnly> DaysOf(DateOnly weekStart) =>
        Enumerable.Range(0, Days).Select(i => weekStart.AddDays(i));

    /// <summary>The last working day of that week (Friday).</summary>
    public static DateOnly LastDay(DateOnly weekStart) => weekStart.AddDays(Days - 1);

    public static bool IsWorkDay(DateOnly date) => ((int)date.DayOfWeek + 6) % 7 < Days;

    public static bool IsWorkDay(DateTime date) => IsWorkDay(DateOnly.FromDateTime(date));
}
