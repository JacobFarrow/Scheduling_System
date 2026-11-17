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

    /// <summary>The Monday of the week to show.</summary>
    [Parameter, EditorRequired] public DateOnly WeekStart { get; set; }

    [Parameter] public IReadOnlyList<CalendarItem> Items { get; set; } = [];

    /// <summary>Today's date (to highlight it). Leave empty to not highlight.</summary>
    [Parameter] public DateOnly? Today { get; set; }

    /// <summary>Minutes past midnight right now, to draw the red "now" line.</summary>
    [Parameter] public int? NowMinutes { get; set; }

    [Parameter] public int StartHour { get; set; } = 6;
    [Parameter] public int EndHour { get; set; } = 22;
    [Parameter] public int HourHeight { get; set; } = 48;

    /// <summary>Drag/resize snaps to this many minutes.</summary>
    [Parameter] public int SnapMinutes { get; set; } = 15;

    /// <summary>Hour to scroll to when the calendar first shows.</summary>
    [Parameter] public int ScrollToHour { get; set; } = 7;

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

    private int TotalHeight => (EndHour - StartHour) * HourHeight;

    // Which side-by-side "lane" each block sits in when blocks overlap (lane number, number of lanes)
    private Dictionary<string, (int Lane, int Lanes)> _lanes = [];

    protected override void OnParametersSet()
    {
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

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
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

            _instance = await _module.InvokeAsync<IJSObjectReference>("init", _scroll, _selfRef, new
            {
                startHour = StartHour,
                endHour = EndHour,
                hourHeight = HourHeight,
                snap = SnapMinutes,
                scrollToHour = ScrollToHour
            });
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

    private double Px(TimeOnly t) => (Minutes(t) - StartHour * 60) / 60.0 * HourHeight;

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
