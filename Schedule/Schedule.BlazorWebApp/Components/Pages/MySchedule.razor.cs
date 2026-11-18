using System.Security.Claims;
using Schedule.BlazorWebApp.Common;
using Schedule.BlazorWebApp.Services;
using Schedule.BlazorWebApp.Components.Calendar;
using Schedule.BlazorWebApp.Components.Dialogs;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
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
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IClock Clock { get; set; } = default!;
    [Inject] private ProfileService Profiles { get; set; } = default!;

    // Blazor gives every page the signed-in user through this
    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    private Employee? _employee;
    private DateOnly _today;
    private int _nowMinutes;
    private DateOnly _weekStart;
    private List<CalendarItem> _items = [];
    private string? _loadError;

    // Stops a second pop-up opening if someone drags again while one is already open
    private bool _popupOpen;

    private DateOnly ThisWeekStart => ScheduleService.WeekStartOf(_today);

    private string WeekLabel
    {
        get
        {
            DateOnly end = WorkWeek.LastDay(_weekStart);
            return _weekStart.Month == end.Month
                ? $"{_weekStart:MMMM d} – {end.Day}, {end.Year}"
                : $"{_weekStart:MMM d} – {end:MMM d}, {end.Year}";
        }
    }

    protected override async Task OnInitializedAsync()
    {
        DateTimeOffset now = Clock.Now;
        _today = DateOnly.FromDateTime(now.DateTime);
        _nowMinutes = now.Hour * 60 + now.Minute;
        _weekStart = ThisWeekStart;

        // How they like this page to open (set on their profile; null = automatic)
        _preferredView = (await Profiles.GetAsync())?.MyScheduleView;
        _preferenceLoaded = true;
        ApplyDefaultView();

        // Their hours in the group they're looking at right now
        _employee = (await Groups.GetAsync())?.Me;
        if (_employee == null)
        {
            _loadError = "You're not in a group right now, so there's nowhere to add hours. " +
                         "Employees: ask a supervisor to check your account. Supervisors: create or join a group from the group menu at the top.";
            return;
        }

        await LoadWeekAsync();
    }

    private async Task LoadWeekAsync()
    {
        if (_employee == null)
        {
            return;
        }

        List<ShiftOccurrence> week = await ScheduleService.GetWeekAsync(_employee.Id, _weekStart);
        List<Meeting> meetings = await MeetingService.GetWeekAsync(_employee.GroupId, _weekStart, _employee.Id);

        IEnumerable<CalendarItem> shiftItems = week.Select(o => new CalendarItem
        {
            Key = $"shift-{o.ShiftId}-{o.Date:yyyyMMdd}",
            Date = o.Date,
            Start = o.StartTime,
            End = o.EndTime,
            Kind = o.IsRecurring ? CalendarItemKind.RecurringShift : CalendarItemKind.Shift,
            Tag = o
        });

        // Meetings you're invited to: shown alongside your hours, but you can't move them
        IEnumerable<CalendarItem> meetingItems = meetings.Select(m => new CalendarItem
        {
            Key = $"meeting-{m.Id}",
            Date = m.Date,
            Start = m.StartTime,
            End = m.EndTime,
            Title = m.Title,
            ShortTitle = "Mtg",
            Kind = CalendarItemKind.Meeting,
            Editable = false,
            Tag = m
        });

        _items = shiftItems.Concat(meetingItems).ToList();
    }

    /// <summary>Hours worked this week (meetings don't count towards the total).</summary>
    private double WeekHours => _items.Where(i => i.Kind != CalendarItemKind.Meeting).Sum(i => i.Hours);

    // ---------- week navigation ----------

    private async Task ChangeWeek(int weeks)
    {
        _weekStart = _weekStart.AddDays(7 * weeks);
        await LoadWeekAsync();
    }

    private async Task GoToToday()
    {
        _weekStart = ThisWeekStart;
        await LoadWeekAsync();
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
        if (_employee == null)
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
            var (copied, skipped) = await ScheduleService.CopyPreviousWeekAsync(_employee.Id, _weekStart);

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

            await LoadWeekAsync();
        }
        finally
        {
            _copying = false;
        }
    }

    // ---------- adding ----------

    private Task AddFromButton()
    {
        // Default to today if it's in the week being shown, otherwise that week's Monday
        DateOnly day = _today >= _weekStart && _today <= WorkWeek.LastDay(_weekStart) ? _today : _weekStart;
        return CreateAsync(new CalendarRange(day, new TimeOnly(9, 0), new TimeOnly(17, 0)));
    }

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

        Result result = await ScheduleService.AddShiftAsync(_employee.Id, choice.Date, choice.Start, choice.End, choice.IsRecurring);
        await AfterChangeAsync(result, "Hours added");
    }

    // ---------- editing (click a block) ----------

    private async Task EditAsync(CalendarItem item)
    {
        if (item.Tag is Meeting meeting)
        {
            await MeetingDetails.ShowAsync(DialogService, meeting);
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

        await LoadWeekAsync();
    }
}
