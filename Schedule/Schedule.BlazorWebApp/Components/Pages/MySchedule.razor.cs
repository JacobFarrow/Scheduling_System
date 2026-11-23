using System.Security.Claims;
using Schedule.BlazorWebApp.Common;
using Schedule.BlazorWebApp.Services;
using Schedule.BlazorWebApp.Components.Calendar;
using Schedule.BlazorWebApp.Components.Dialogs;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;

namespace Schedule.BlazorWebApp.Components.Pages;

public partial class MySchedule : ComponentBase
{
    [Inject] private GroupContext Groups { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ScheduleService ScheduleService { get; set; } = default!;
    [Inject] private MeetingService MeetingService { get; set; } = default!;
    [Inject] private EmployeeService EmployeeService { get; set; } = default!;
    [Inject] private IAuthorizationService AuthorizationService { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IClock Clock { get; set; } = default!;
    [Inject] private ProfileService Profiles { get; set; } = default!;
    [Inject] private DayReportService DayReports { get; set; } = default!;
    [Inject] private HolidayService Holidays { get; set; } = default!;
    [Inject] private TaskService TaskService { get; set; } = default!;

    // Blazor gives every page the signed-in user through this
    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    private Employee? _employee;
    private DateOnly _today;
    private int _nowMinutes;
    private List<CalendarItem> _items = [];

    // Holidays and birthdays for the days in view
    private List<DayMarker> _markers = [];

    /// <summary>When the whole team is in at once (shaded green on the calendar).</summary>
    private List<TogetherTime> _together = [];
    private string? _loadError;
    private MeetingActions _meetingActions = default!;
    private DayReportActions _dayReportActions = default!;

    // Your day reports for the days in view
    private Dictionary<DateOnly, DayReport> _reports = [];

    // Days before the group started sending day reports aren't asked for (today always is)
    private DateOnly _trackedFrom;

    // Day, week or month, and the day / Monday / 1st being shown
    private CalendarSpan _span = CalendarSpan.Week;
    private DateOnly _anchor;

    // Stops a second pop-up opening if someone drags again while one is already open
    private bool _popupOpen;

    private (DateOnly From, DateOnly To) Showing => SpanDates.RangeOf(_span, _anchor);

    /// <summary>The days across the calendar and list: the work week, or just the one day.</summary>
    private int DayCount => _span == CalendarSpan.Day ? 1 : WorkWeek.Days;

    /// <summary>A day to open on (from a meeting notification: my-schedule?date=2026-11-25).</summary>
    [SupplyParameterFromQuery(Name = "date")] public string? Date { get; set; }

    private DateOnly? LinkedDate => DateOnly.TryParseExact(Date, "yyyy-MM-dd", out DateOnly d) ? d : null;

    private string? _shownDate;

    // Already on this page and a notification links to another day: go there
    protected override async Task OnParametersSetAsync()
    {
        if (_employee != null && Date != _shownDate && LinkedDate is DateOnly day)
        {
            _anchor = SpanDates.Anchor(_span, day);
            await LoadAsync();
        }
        _shownDate = Date;
    }

    protected override async Task OnInitializedAsync()
    {
        DateTimeOffset now = Clock.Now;
        _today = DateOnly.FromDateTime(now.DateTime);
        _nowMinutes = now.Hour * 60 + now.Minute;
        _anchor = SpanDates.Anchor(_span, LinkedDate ?? _today);
        _shownDate = Date;

        // How they like this page to open (set on their profile; null = automatic)
        _preferredView = (await Profiles.GetAsync())?.MyScheduleView;
        _preferenceLoaded = true;
        ApplyDefaultView();

        ClaimsPrincipal user = (await AuthState).User;
        _dayReportActions = new DayReportActions(DialogService, DayReports, TaskService, Snackbar, Clock);
        _meetingActions = new MeetingActions(DialogService, MeetingService, Snackbar)
        {
            IsBoss = (await AuthorizationService.AuthorizeAsync(user, Security.Policies.Boss)).Succeeded,
            MyUserId = ClaimsHelper.UserId(user)
        };

        // Their hours in the group they're looking at right now
        _employee = (await Groups.GetAsync())?.Me;
        if (_employee == null)
        {
            _loadError = "You're not in a group right now, so there's nowhere to add hours. " +
                         "Employees: ask a supervisor to check your account. Supervisors: create or join a group from the group menu at the top.";
            return;
        }

        _meetingActions.GroupId = _employee.GroupId;
        _meetingActions.Me = _employee;
        _meetingActions.People = (await EmployeeService.GetTeamAsync(_employee.GroupId))
            .OrderBy(p => p.Id == _employee.Id ? 0 : 1).ThenBy(p => p.Name).ToList();

        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_employee == null)
        {
            return;
        }

        (DateOnly from, DateOnly to) = Showing;
        List<ShiftOccurrence> shifts = await ScheduleService.GetRangeAsync(_employee.GroupId, _employee.Id, from, to);
        List<Meeting> meetings = await MeetingService.GetRangeAsync(_employee.GroupId, from, to, _employee.Id);
        // When everyone's in: a whole week at a time, so the day view counts the same people as the week
        DateOnly weekFrom = ScheduleService.WeekStartOf(from), weekTo = ScheduleService.WeekStartOf(to).AddDays(6);
        _together = Together.EveryoneInByWeek(await ScheduleService.GetTeamRangeAsync(_employee.GroupId, weekFrom, weekTo))
            .Where(t => t.Date >= from && t.Date <= to).ToList();
        _markers = DayMarker.Build(await Holidays.GetAsync(_employee.GroupId, from, to),
            HolidayService.Birthdays(_meetingActions.People, from, to));
        _reports = (await DayReports.GetRangeAsync(_employee.GroupId, from, to, _employee.Id)).ToDictionary(r => r.Date);
        _trackedFrom = await DayReports.GetFirstDateAsync(_employee.GroupId) ?? _today;

        // Your hours, in the usual blue (or purple for repeating ones), and you can drag them
        Employee me = _employee;
        IEnumerable<CalendarItem> shiftItems = shifts.Select(o =>
            MeetingItem.Shift(o, me, inTheirColour: false, editable: true, DayReportInfo.For(o.Date, _reports.GetValueOrDefault(o.Date), _today, _trackedFrom)));
        _workedDays = shifts.Select(o => o.Date).ToHashSet();

        // Meetings you're invited to: shown alongside your hours, but they can't be dragged
        _items = shiftItems.Concat(meetings.Select(MeetingItem.From)).ToList();
    }

    /// <summary>Hours worked in what's shown (meetings don't count towards the total).</summary>
    private double TotalHours => _items.Where(i => i.Kind != CalendarItemKind.Meeting).Sum(i => i.Hours);

    // ---------- moving between days, weeks and months ----------

    private async Task Move(int steps)
    {
        _anchor = SpanDates.Move(_span, _anchor, steps);
        await LoadAsync();
    }

    private async Task GoToToday()
    {
        _anchor = SpanDates.Anchor(_span, _today);
        await LoadAsync();
    }

    /// <summary>Day / Week / Month: stays around the same date (today if it's in view).</summary>
    private async Task SetSpan(CalendarSpan span)
    {
        (DateOnly from, DateOnly to) = Showing;
        DateOnly around = _today >= from && _today <= to ? _today : _anchor;
        _span = span;
        _anchor = SpanDates.Anchor(span, around);
        await LoadAsync();
    }

    /// <summary>Clicking a day in the month view opens it in the day view.</summary>
    private async Task OpenDay(DateOnly day)
    {
        _span = CalendarSpan.Day;
        _anchor = SpanDates.Anchor(CalendarSpan.Day, day);
        await LoadAsync();
    }

    /// <summary>The day the Add hours and New meeting buttons start on: today if it's shown, otherwise the first day shown.</summary>
    private DateOnly DefaultDay
    {
        get
        {
            (DateOnly from, DateOnly to) = Showing;
            if (_today >= from && _today <= to && WorkWeek.IsWorkDay(_today))
            {
                return _today;
            }
            return _span == CalendarSpan.Month ? SpanDates.Anchor(CalendarSpan.Day, _anchor) : _anchor;
        }
    }

    // ---------- calendar or list ----------

    private bool _listView;
    private string? _preferredView;
    private bool _preferenceLoaded;
    private bool? _narrow;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _narrow = await DeviceIsNarrowAsync();
            if (ApplyDefaultView())
            {
                StateHasChanged();
            }
        }
    }

    /// <summary>
    /// Opens the view they picked on their profile. "Automatic" uses the list on phones
    /// (dragging on a calendar is awkward on a touchscreen). Returns true if the view changed.
    /// </summary>
    private bool ApplyDefaultView()
    {
        if (!_preferenceLoaded)
        {
            return false;
        }

        bool before = _listView;
        if (_preferredView != null)
        {
            _listView = _preferredView == "List";
        }
        else if (_narrow == true)
        {
            _listView = true;
        }
        return _listView != before;
    }

    private async Task<bool> DeviceIsNarrowAsync()
    {
        try
        {
            await using IJSObjectReference device = await JS.InvokeAsync<IJSObjectReference>("import", "./js/device.js");
            return await device.InvokeAsync<bool>("isNarrow", 700);
        }
        catch (JSDisconnectedException)
        {
            return false;
        }
    }

    /// <summary>The "+" on a day in the list view: add 9–5 that day (changeable in the pop-up).</summary>
    private Task AddOnDayAsync(DateOnly day) =>
        CreateAsync(new CalendarRange(day, new TimeOnly(9, 0), new TimeOnly(17, 0)));

    // ---------- copy last week ----------

    private bool _copying;

    private async Task CopyLastWeekAsync()
    {
        if (_employee == null || _span != CalendarSpan.Week)
        {
            return;
        }

        // If this week already has hours of its own, check first (overlapping blocks are skipped either way)
        bool hasOwnHours = _items.Any(i => i.Kind == CalendarItemKind.Shift);
        if (hasOwnHours)
        {
            bool? go = await DialogService.ShowMessageBoxAsync(
                "Copy last week?",
                "This week already has some hours. Last week's hours will be added alongside them, " +
                "skipping any that would overlap.",
                yesText: "Copy", cancelText: "Cancel");
            if (go != true)
            {
                return;
            }
        }

        _copying = true;
        try
        {
            var (copied, skipped) = await ScheduleService.CopyPreviousWeekAsync(_employee.Id, _anchor);

            if (copied == 0 && skipped == 0)
            {
                Snackbar.Add("Last week had no one-off hours to copy. (Repeating hours already show every week.)", Severity.Info);
            }
            else if (copied == 0)
            {
                Snackbar.Add($"Nothing copied: last week's hours would overlap hours already in this week.", Severity.Warning);
            }
            else
            {
                string message = $"Copied {copied} block{(copied == 1 ? "" : "s")} from last week";
                if (skipped > 0)
                {
                    message += $" ({skipped} skipped because they'd overlap)";
                }
                Snackbar.Add(message, copied > 0 ? Severity.Success : Severity.Warning);
            }

            await LoadAsync();
        }
        finally
        {
            _copying = false;
        }
    }

    // ---------- day reports ----------

    private HashSet<DateOnly> _workedDays = [];

    /// <summary>The days in view that need (or have) a report: days you worked, up to today, plus any you reported on.</summary>
    private List<(DateOnly Day, DayReportStatus Status)> ReportDays
    {
        get
        {
            (DateOnly from, DateOnly to) = Showing;
            return _workedDays.Concat(_reports.Keys).Distinct()
                .Where(d => d >= from && d <= to && d <= _today && (d >= _trackedFrom || _reports.ContainsKey(d)))
                .OrderBy(d => d)
                .Select(d => (d, DayReportService.StatusOf(d, _reports.GetValueOrDefault(d), _today)))
                .ToList();
        }
    }

    private static string RsClass(DayReportStatus s) => s switch
    {
        DayReportStatus.Sent => "ok",
        DayReportStatus.Missing => "missing",
        _ => "due"
    };

    private static string RsIcon(DayReportStatus s) => s switch
    {
        DayReportStatus.Sent => Icons.Material.Rounded.CheckCircle,
        _ => Icons.Material.Rounded.EditNote
    };

    private static string RsText(DayReportStatus s) => s switch
    {
        DayReportStatus.Sent => "Sent",
        DayReportStatus.Missing => "Write it",
        _ => "Write it"
    };

    private async Task WriteReportAsync(DateOnly day)
    {
        if (_employee != null && await _dayReportActions.OpenAsync(_employee.Id, _employee.GroupId, day))
        {
            await LoadAsync();
        }
    }

    // ---------- adding hours ----------

    private Task AddFromButton() =>
        CreateAsync(new CalendarRange(DefaultDay, new TimeOnly(9, 0), new TimeOnly(17, 0)));

    private async Task CreateAsync(CalendarRange range)
    {
        if (_employee == null)
        {
            return;
        }

        ShiftDialogResult? choice = await OpenDialogAsync(range.Date, range.Start, range.End, isRecurring: false, existing: null);
        if (choice == null)
        {
            return;
        }

        // One block per chosen day (e.g. Monday and Wednesday), so each can be changed on its own later
        Result result = Result.Ok();
        foreach (DateOnly day in choice.Days)
        {
            Result added = await ScheduleService.AddShiftAsync(_employee.Id, day, choice.Start, choice.End, choice.IsRecurring);
            if (!added.Success)
            {
                result = Result.Fail(choice.Days.Count > 1 ? $"{day:dddd}: {added.Error}" : added.Error);
                break;
            }
        }
        await AfterChangeAsync(result, "Hours added");
    }

    // ---------- meetings (the same as on the Team page) ----------

    private async Task NewMeetingFromButton()
    {
        if (_employee != null && !_popupOpen &&
            await _meetingActions.CreateAsync(new CalendarRange(DefaultDay, new TimeOnly(10, 0), new TimeOnly(11, 0))))
        {
            await LoadAsync();
        }
    }

    // ---------- editing (click a block) ----------

    private async Task EditAsync(CalendarItem item)
    {
        if (item.Tag is Meeting meeting)
        {
            // Your own meetings (or any, for supervisors) open to be changed; others just show their details
            if (await _meetingActions.OpenAsync(meeting))
            {
                await LoadAsync();
            }
            return;
        }

        if (_employee == null || item.Tag is not ShiftOccurrence occ)
        {
            return;
        }

        ShiftDialogResult? choice = await OpenDialogAsync(occ.Date, occ.StartTime, occ.EndTime, occ.IsRecurring, existing: occ);
        if (choice == null)
        {
            return;
        }

        Result result;
        if (choice.Action == ShiftDialogAction.Delete)
        {
            result = await ScheduleService.DeleteOccurrenceAsync(_employee.Id, occ.ShiftId, occ.Date, choice.Scope);
            await AfterChangeAsync(result, "Hours removed");
            return;
        }

        bool unchanged = choice.Date == occ.Date && choice.Start == occ.StartTime &&
                         choice.End == occ.EndTime && choice.IsRecurring == occ.IsRecurring;
        if (unchanged)
        {
            return;
        }

        result = await ScheduleService.UpdateOccurrenceAsync(_employee.Id, occ.ShiftId, occ.Date,
            choice.Date, choice.Start, choice.End, choice.IsRecurring, choice.Scope);
        await AfterChangeAsync(result, "Hours updated");
    }

    // ---------- dragging a block ----------

    private async Task ChangeAsync(CalendarItemChange change)
    {
        if (_employee == null || change.Item.Tag is not ShiftOccurrence occ)
        {
            return;
        }

        ChangeScope scope = ChangeScope.ThisWeekOnly;
        if (occ.IsRecurring)
        {
            if (_popupOpen)
            {
                return;
            }

            bool? onlyThisWeek;
            _popupOpen = true;
            try
            {
                onlyThisWeek = await DialogService.ShowMessageBoxAsync(
                    "Change repeating hours",
                    "These hours repeat every week. Which weeks should change?",
                    yesText: "Only this week",
                    noText: "This and following weeks",
                    cancelText: "Cancel");
            }
            finally
            {
                _popupOpen = false;
            }

            if (onlyThisWeek == null)
            {
                return; // cancelled: the block snaps back
            }
            scope = onlyThisWeek.Value ? ChangeScope.ThisWeekOnly : ChangeScope.ThisAndFollowingWeeks;
        }

        Result result = await ScheduleService.UpdateOccurrenceAsync(_employee.Id, occ.ShiftId, occ.Date,
            change.Date, change.Start, change.End, occ.IsRecurring, scope);
        await AfterChangeAsync(result, successMessage: null);
    }

    // ---------- helpers ----------

    private async Task<ShiftDialogResult?> OpenDialogAsync(DateOnly date, TimeOnly start, TimeOnly end, bool isRecurring,
        ShiftOccurrence? existing)
    {
        var parameters = new DialogParameters<ShiftDialog>
        {
            { d => d.Date, date },
            { d => d.Start, start },
            { d => d.End, end },
            { d => d.IsRecurring, isRecurring },
            { d => d.IsExisting, existing != null },
            { d => d.WasRecurring, existing?.IsRecurring ?? false }
        };
        var options = new DialogOptions { MaxWidth = MaxWidth.Small, CloseButton = true };

        if (_popupOpen)
        {
            return null;
        }

        _popupOpen = true;
        try
        {
            IDialogReference dialog = await DialogService.ShowAsync<ShiftDialog>(null, parameters, options);
            DialogResult? result = await dialog.Result;

            return result is { Canceled: false, Data: ShiftDialogResult choice } ? choice : null;
        }
        finally
        {
            _popupOpen = false;
        }
    }

    private async Task AfterChangeAsync(Result result, string? successMessage)
    {
        if (!result.Success)
        {
            Snackbar.Add(result.Error, Severity.Error);
        }
        else if (successMessage != null)
        {
            Snackbar.Add(successMessage, Severity.Success);
        }

        await LoadAsync();
    }
}
