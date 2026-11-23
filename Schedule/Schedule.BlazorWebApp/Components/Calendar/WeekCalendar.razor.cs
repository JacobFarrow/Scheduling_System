using Schedule.BlazorWebApp.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Schedule.BlazorWebApp.Components.Calendar;

/// <summary>A new block was drawn on the calendar.</summary>
public record CalendarRange(DateOnly Date, TimeOnly Start, TimeOnly End);

/// <summary>An existing block was moved or resized.</summary>
public record CalendarItemChange(CalendarItem Item, DateOnly Date, TimeOnly Start, TimeOnly End);

public partial class WeekCalendar : ComponentBase, IAsyncDisposable
{
    [Inject] private IJSRuntime JS { get; set; } = default!;

    /// <summary>The first day to show: the Monday of the week, or the one day in the day view.</summary>
    [Parameter, EditorRequired] public DateOnly WeekStart { get; set; }

    /// <summary>How many days, side by side (the work week, or 1 for the day view).</summary>
    [Parameter] public int Days { get; set; } = WorkWeek.Days;

    [Parameter] public IReadOnlyList<CalendarItem> Items { get; set; } = [];

    /// <summary>Holidays and birthdays, shown under each day's date.</summary>
    [Parameter] public IReadOnlyList<DayMarker> Markers { get; set; } = [];

    /// <summary>Times when the whole team is in at once: shaded green behind the blocks.</summary>
    [Parameter] public IReadOnlyList<Schedule.Core.Services.TogetherTime> TogetherTimes { get; set; } = [];

    /// <summary>Today's date (to highlight it). Leave empty to not highlight.</summary>
    [Parameter] public DateOnly? Today { get; set; }

    /// <summary>Minutes past midnight right now, to draw the red "now" line.</summary>
    [Parameter] public int? NowMinutes { get; set; }

    /// <summary>The calendar shows this part of the day (more if anything falls outside it).</summary>
    [Parameter] public TimeOnly DayStart { get; set; } = WorkWeek.DayStart;
    [Parameter] public TimeOnly DayEnd { get; set; } = WorkWeek.DayEnd;

    /// <summary>How tall one hour is (on phones it can be less, so the day fits the screen).</summary>
    [Parameter] public int HourHeight { get; set; } = 48;

    /// <summary>Drag/resize snaps to this many minutes.</summary>
    [Parameter] public int SnapMinutes { get; set; } = 15;

    /// <summary>View only: no drawing, moving or resizing (clicking a block still works).</summary>
    [Parameter] public bool ReadOnly { get; set; }

    /// <summary>Show each day's total hours under the date.</summary>
    [Parameter] public bool ShowDayTotals { get; set; } = true;

    [Parameter] public EventCallback<CalendarRange> OnCreate { get; set; }
    [Parameter] public EventCallback<CalendarItemChange> OnChange { get; set; }
    [Parameter] public EventCallback<CalendarItem> OnItemClick { get; set; }

    private ElementReference _scroll;
    private IJSObjectReference? _module;
    private IJSObjectReference? _instance;
    private DotNetObjectReference<WeekCalendar>? _selfRef;

    private int TotalHeight => (int)Math.Ceiling((_endMin - _startMin) / 60.0 * _hourHeight);

    // The part of the day actually drawn (minutes past midnight) and how tall an hour is.
    // On phones the hours are sized to fit the screen height (no scrolling box inside the page).
    private bool _fit;
    private int _screenHeight;
    private int _startMin = 450, _endMin = 1050, _hourHeight = 48;
    private (int Start, int End, int Height) _sentToScript;

    /// <summary>What the browser says about the screen (see WeekCalendar.razor.js).</summary>
    private sealed record ScreenInfo(bool Narrow, int Height);

    // Which side-by-side "lane" each block sits in when blocks overlap (lane number, number of lanes)
    private Dictionary<string, (int Lane, int Lanes)> _lanes = [];

    protected override void OnParametersSet()
    {
        WorkOutHours();
        _lanes = [];
        foreach (IGrouping<DateOnly, CalendarItem> day in Items.GroupBy(i => i.Date))
        {
            AssignLanes(day.OrderBy(i => i.Start).ThenByDescending(i => i.End).ToList());
        }
    }

    /// <summary>
    /// Like Google Calendar: blocks that overlap are drawn next to each other instead of on top of each other.
    /// Each group of overlapping blocks shares the day's width equally.
    /// </summary>
    private void AssignLanes(List<CalendarItem> dayItems)
    {
        var group = new List<(CalendarItem Item, int Lane)>();
        var laneEnds = new List<TimeOnly>();
        TimeOnly groupEnd = TimeOnly.MinValue;

        void FinishGroup()
        {
            foreach ((CalendarItem item, int lane) in group)
            {
                _lanes[item.Key] = (lane, laneEnds.Count);
            }
            group.Clear();
            laneEnds.Clear();
        }

        foreach (CalendarItem item in dayItems)
        {
            if (group.Count > 0 && item.Start >= groupEnd)
            {
                FinishGroup();
            }

            int lane = laneEnds.FindIndex(end => end <= item.Start);
            if (lane == -1)
            {
                lane = laneEnds.Count;
                laneEnds.Add(item.End);
            }
            else
            {
                laneEnds[lane] = item.End;
            }

            group.Add((item, lane));
            groupEnd = group.Count == 1 || item.End > groupEnd ? item.End : groupEnd;
        }

        FinishGroup();
    }

    private int LaneCount(CalendarItem item) => _lanes.TryGetValue(item.Key, out var l) ? l.Lanes : 1;

    private string LaneStyle(CalendarItem item)
    {
        (int lane, int lanes) = _lanes.GetValueOrDefault(item.Key, (0, 1));
        return FormattableString.Invariant(
            $"left:calc({lane * 100.0 / lanes:0.###}% + 2px);width:calc({100.0 / lanes:0.###}% - 5px);right:auto;");
    }

    private static string ColorStyle(CalendarItem item) =>
        item.Color == null ? "" : $"--item-color:{item.Color};";

    /// <summary>
    /// Which part of the day to draw, and how tall each hour is. Normally DayStart to DayEnd (7:30 AM to 5:30 PM);
    /// if anything this week starts earlier or ends later, the calendar stretches to the whole hour around it.
    /// On phones the hours are sized so the day fits on the screen.
    /// </summary>
    private void WorkOutHours()
    {
        int start = Minutes(DayStart), end = Minutes(DayEnd);
        if (Items.Count > 0)
        {
            int earliest = Items.Min(i => Minutes(i.Start));
            int latest = Items.Max(i => Minutes(i.End));
            if (earliest < start)
            {
                start = earliest / 60 * 60; // back to the hour
            }
            if (latest > end)
            {
                end = (latest + 59) / 60 * 60; // on to the next hour
            }
        }
        _startMin = Math.Max(0, start);
        _endMin = Math.Clamp(end, _startMin + 60, 24 * 60);

        // On phones, _screenHeight is the room left below the day names and above the bottom tabs
        _hourHeight = _fit
            ? Math.Clamp(_screenHeight * 60 / (_endMin - _startMin), 28, HourHeight)
            : HourHeight;
    }

    /// <summary>Where the faint hour lines start, so they sit on the hours even when the day starts at :30.</summary>
    private string HourLineOffset() =>
        FormattableString.Invariant($"{(60 - _startMin % 60) % 60 / 60.0 * _hourHeight:0.##}px");

    /// <summary>
    /// What fits in a phone's narrow day column: the block's short title (initials on the Team calendar, "Mtg"),
    /// or otherwise its times, like "9a–5p" or "12:30–5p".
    /// </summary>
    private static string PhoneLabel(CalendarItem item)
    {
        if (item.ShortTitle != null)
        {
            return item.ShortTitle;
        }

        static string Short(TimeOnly t, bool withSuffix) =>
            (t.Minute == 0 ? t.ToString("%h") : t.ToString("h:mm")) + (withSuffix ? (t.Hour < 12 ? "a" : "p") : "");

        bool sameHalf = item.Start.Hour < 12 == item.End.Hour < 12;
        return $"{Short(item.Start, !sameHalf)}–{Short(item.End, true)}";
    }

    private object ScriptOptions() => new
    {
        startMinute = _startMin,
        endMinute = _endMin,
        hourHeight = _hourHeight,
        snap = SnapMinutes
    };

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            // A different week can need a different range of hours: tell the dragging code
            if (_instance != null && !_disposed && _sentToScript != (_startMin, _endMin, _hourHeight))
            {
                _sentToScript = (_startMin, _endMin, _hourHeight);
                try
                {
                    await _instance.InvokeVoidAsync("update", ScriptOptions());
                }
                catch (JSDisconnectedException)
                {
                    // The browser tab was closed
                }
            }
            return;
        }

        // The page can swap the calendar out (e.g. to the roster or list) while this is still setting up,
        // so stop quietly if it's been removed in the meantime
        try
        {
            _selfRef = DotNetObjectReference.Create(this);
            _module = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/Calendar/WeekCalendar.razor.js");
            if (_disposed)
            {
                return;
            }

            // Phones: fit the hours to the week and the screen
            ScreenInfo screen = await _module.InvokeAsync<ScreenInfo>("screenInfo", 700, _scroll);
            if (screen.Narrow)
            {
                _fit = true;
                _screenHeight = screen.Height;
                WorkOutHours();
                StateHasChanged();
            }

            _sentToScript = (_startMin, _endMin, _hourHeight);
            _instance = await _module.InvokeAsync<IJSObjectReference>("init", _scroll, _selfRef, ScriptOptions());
            if (_disposed)
            {
                await _instance.InvokeVoidAsync("dispose");
                await _instance.DisposeAsync();
            }
        }
        catch (Exception ex) when (_disposed && ex is ObjectDisposedException or JSException or JSDisconnectedException or TaskCanceledException)
        {
            // Removed while setting up: nothing to show, nothing to clean up
        }
        catch (JSDisconnectedException)
        {
            // The browser tab was closed
        }
    }

    private bool _disposed;

    // ---------- called from JavaScript ----------

    [JSInvokable]
    public Task JsCreate(int dayIndex, int startMinutes, int endMinutes) =>
        OnCreate.InvokeAsync(new CalendarRange(WeekStart.AddDays(dayIndex), ToTime(startMinutes), ToTime(endMinutes)));

    [JSInvokable]
    public async Task JsChange(string key, int dayIndex, int startMinutes, int endMinutes)
    {
        CalendarItem? item = Items.FirstOrDefault(i => i.Key == key);
        if (item != null)
        {
            await OnChange.InvokeAsync(new CalendarItemChange(item, WeekStart.AddDays(dayIndex), ToTime(startMinutes), ToTime(endMinutes)));
        }
    }

    [JSInvokable]
    public async Task JsClick(string key)
    {
        CalendarItem? item = Items.FirstOrDefault(i => i.Key == key);
        if (item != null)
        {
            await OnItemClick.InvokeAsync(item);
        }
    }

    // ---------- helpers ----------

    private static int Minutes(TimeOnly t) => t.Hour * 60 + t.Minute;

    // 24:00 can't be a TimeOnly, so the very end of the day becomes 23:59
    private static TimeOnly ToTime(int minutes) => minutes >= 24 * 60 ? new TimeOnly(23, 59) : new TimeOnly(minutes / 60, minutes % 60);

    private double Px(TimeOnly t) => (Minutes(t) - _startMin) / 60.0 * _hourHeight;

    private static string FormatHour(int hour) => new TimeOnly(hour, 0).ToString("h tt");

    private static string FormatTime(TimeOnly t) => t.Minute == 0 ? t.ToString("h tt") : t.ToString("h:mm tt");

    private static string KindClass(CalendarItem item) => item.Kind switch
    {
        CalendarItemKind.Meeting => "meeting",
        _ when item.Color != null => "custom",
        CalendarItemKind.RecurringShift => "recurring",
        _ => "shift"
    };

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        try
        {
            if (_instance != null)
            {
                await _instance.InvokeVoidAsync("dispose");
                await _instance.DisposeAsync();
            }
            if (_module != null)
            {
                await _module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // The browser tab was closed; nothing to clean up
        }

        _selfRef?.Dispose();
        GC.SuppressFinalize(this);
    }
}
