using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Byui.Schedule.BlazorWebApp.Components.Calendar;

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

    [Parameter] public EventCallback<CalendarRange> OnCreate { get; set; }
    [Parameter] public EventCallback<CalendarItemChange> OnChange { get; set; }
    [Parameter] public EventCallback<CalendarItem> OnItemClick { get; set; }

    private ElementReference _scroll;
    private IJSObjectReference? _module;
    private IJSObjectReference? _instance;
    private DotNetObjectReference<WeekCalendar>? _selfRef;

    private int TotalHeight => (EndHour - StartHour) * HourHeight;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        _selfRef = DotNetObjectReference.Create(this);
        _module = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/Calendar/WeekCalendar.razor.js");
        _instance = await _module.InvokeAsync<IJSObjectReference>("init", _scroll, _selfRef, new
        {
            startHour = StartHour,
            endHour = EndHour,
            hourHeight = HourHeight,
            snap = SnapMinutes,
            scrollToHour = ScrollToHour
        });
    }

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

    private static string KindClass(CalendarItemKind kind) => kind switch
    {
        CalendarItemKind.RecurringShift => "recurring",
        CalendarItemKind.Meeting => "meeting",
        _ => "shift"
    };

    public async ValueTask DisposeAsync()
    {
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
