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
using DetailLine = Schedule.BlazorWebApp.Components.Dialogs.DetailsDialog.DetailLine;

namespace Schedule.BlazorWebApp.Components.Pages;

public enum TeamView
{
    Calendar,
    Roster,
    List
}

public partial class Team : ComponentBase
{
    [Inject] private EmployeeService EmployeeService { get; set; } = default!;
    [Inject] private GroupContext Groups { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ScheduleService ScheduleService { get; set; } = default!;
    [Inject] private MeetingService MeetingService { get; set; } = default!;
    [Inject] private IAuthorizationService AuthorizationService { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IClock Clock { get; set; } = default!;
    [Inject] private ProfileService Profiles { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    private TeamView _view = TeamView.Calendar;
    private DateOnly _today;
    private int _nowMinutes;
    private DateOnly _weekStart;
    private bool _loading = true;
    private bool _isBoss;
    private string _myUserId = "";
    private bool _popupOpen;
    private int _groupId;

    private Employee? _me;
    private List<Employee> _people = [];
    private List<ShiftOccurrence> _shifts = [];
    private List<Meeting> _meetings = [];
    private readonly HashSet<int> _hidden = [];

    private DateOnly ThisWeekStart => ScheduleService.WeekStartOf(_today);

    private IEnumerable<Employee> VisiblePeople => _people.Where(p => !_hidden.Contains(p.Id));

    private IEnumerable<ShiftOccurrence> VisibleShifts => _shifts.Where(s => !_hidden.Contains(s.EmployeeId));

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

    /// <summary>Everything to draw on the calendar grid: visible people's hours, then meetings.</summary>
    private List<CalendarItem> CalendarItems
    {
        get
        {
            Dictionary<int, Employee> byId = _people.ToDictionary(p => p.Id);

            IEnumerable<CalendarItem> shifts = VisibleShifts
                .Where(s => byId.ContainsKey(s.EmployeeId))
                .Select(s => new CalendarItem
                {
                    Key = $"shift-{s.ShiftId}-{s.Date:yyyyMMdd}",
                    Date = s.Date,
                    Start = s.StartTime,
                    End = s.EndTime,
                    Title = FirstName(byId[s.EmployeeId]),
                    ShortTitle = Initials(byId[s.EmployeeId].Name),
                    Kind = s.IsRecurring ? CalendarItemKind.RecurringShift : CalendarItemKind.Shift,
                    Color = ColorFor(byId[s.EmployeeId]),
                    Editable = false,
                    Tag = s
                });

            IEnumerable<CalendarItem> meetings = _meetings.Select(m => new CalendarItem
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

            return shifts.Concat(meetings).ToList();
        }
    }

    protected override async Task OnInitializedAsync()
    {
        DateTimeOffset now = Clock.Now;
        _today = DateOnly.FromDateTime(now.DateTime);
        _nowMinutes = now.Hour * 60 + now.Minute;
        _weekStart = ThisWeekStart;

        ClaimsPrincipal user = (await AuthState).User;
        _isBoss = (await AuthorizationService.AuthorizeAsync(user, Security.Policies.Boss)).Succeeded;
        _myUserId = ClaimsHelper.UserId(user);

        // How they like this page to open (set on their profile; null = automatic)
        _preferredView = Enum.TryParse((await Profiles.GetAsync())?.TeamView, out TeamView v) ? v : null;
        _preferenceLoaded = true;
        ApplyDefaultView();

        CurrentGroup? current = await Groups.GetAsync();
        if (current == null)
        {
            _loading = false;
            return; // not in any group: the page shows an empty team
        }
        _groupId = current.Group.Id;
        _me = current.Me;

        await LoadWeekAsync();
    }

    private async Task LoadWeekAsync()
    {
        if (_groupId == 0)
        {
            return;
        }

        _loading = true;

        List<Employee> everyone = await EmployeeService.GetTeamAsync(_groupId);
        // You first, then everyone else by name
        _people = everyone.OrderBy(p => p.Id == _me?.Id ? 0 : 1).ThenBy(p => p.Name).ToList();

        _shifts = await ScheduleService.GetTeamWeekAsync(_groupId, _weekStart);

        // Supervisors see every meeting in the group; everyone else sees the ones they're invited to or created
        _meetings = _isBoss
            ? await MeetingService.GetWeekAsync(_groupId, _weekStart, attendeeId: null)
            : await MeetingService.GetWeekAsync(_groupId, _weekStart, _me!.Id, orCreatedBy: _myUserId);

        _loading = false;
    }

    // ---------- toolbar ----------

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

    private void TogglePerson(int employeeId)
    {
        if (!_hidden.Remove(employeeId))
        {
            _hidden.Add(employeeId);
        }
    }

    // ---------- meetings (anyone can add one; supervisors can change any, others only their own) ----------

    private bool CanEdit(Meeting m) => _isBoss || m.CreatedById == _myUserId;

    /// <summary>Supervisors can change any meeting; everyone else only meetings they created.</summary>
    private string? OnlyIfCreatedBy => _isBoss ? null : _myUserId;

    /// <summary>The "+" on a day in the list view: a new meeting that day, 10–11 to start with.</summary>
    private Task NewMeetingOnDayAsync(DateOnly day) =>
        NewMeetingAsync(new CalendarRange(day, new TimeOnly(10, 0), new TimeOnly(11, 0)));

    private TeamView? _preferredView;
    private bool _preferenceLoaded;
    private bool? _narrow;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        try
        {
            await using IJSObjectReference device = await JS.InvokeAsync<IJSObjectReference>("import", "./js/device.js");
            _narrow = await device.InvokeAsync<bool>("isNarrow", 700);
            if (ApplyDefaultView())
            {
                StateHasChanged();
            }
        }
        catch (JSDisconnectedException)
        {
            // The page was closed; nothing to do
        }
    }

    /// <summary>
    /// Opens the view they picked on their profile. "Automatic" uses the list on phones
    /// (the calendar and roster are cramped on a small screen). Returns true if the view changed.
    /// </summary>
    private bool ApplyDefaultView()
    {
        if (!_preferenceLoaded)
        {
            return false;
        }

        TeamView before = _view;
        if (_preferredView is TeamView preferred)
        {
            _view = preferred;
        }
        else if (_narrow == true)
        {
            _view = TeamView.List;
        }
        return _view != before;
    }

    private Task NewMeetingFromButton()
    {
        DateOnly day = _today >= _weekStart && _today <= WorkWeek.LastDay(_weekStart) ? _today : _weekStart;
        return NewMeetingAsync(new CalendarRange(day, new TimeOnly(10, 0), new TimeOnly(11, 0)));
    }

    /// <summary>Drag on the calendar (or press New meeting) to create a meeting.</summary>
    private async Task NewMeetingAsync(CalendarRange range)
    {
        if (_groupId == 0)
        {
            return;
        }

        MeetingDialogResult? choice = await OpenMeetingDialogAsync(null, range);
        if (choice?.Action != MeetingDialogAction.Save)
        {
            return;
        }

        Result result = await MeetingService.CreateAsync(_groupId, choice.Input);
        await AfterChangeAsync(result, "Meeting created");
    }

    private async Task EditMeetingAsync(Meeting meeting)
    {
        MeetingDialogResult? choice = await OpenMeetingDialogAsync(meeting, null);
        if (choice == null)
        {
            return;
        }

        if (choice.Action == MeetingDialogAction.Delete)
        {
            bool? confirmed = await DialogService.ShowMessageBoxAsync(
                "Delete meeting?",
                $"\"{meeting.Title}\" will be removed from everyone's calendar.",
                yesText: "Delete", cancelText: "Cancel");
            if (confirmed != true)
            {
                return;
            }

            await AfterChangeAsync(await MeetingService.DeleteAsync(_groupId, meeting.Id, OnlyIfCreatedBy), "Meeting deleted");
            return;
        }

        await AfterChangeAsync(await MeetingService.UpdateAsync(_groupId, meeting.Id, choice.Input, OnlyIfCreatedBy), "Meeting updated");
    }

    private async Task<MeetingDialogResult?> OpenMeetingDialogAsync(Meeting? existing, CalendarRange? range)
    {
        if (_popupOpen)
        {
            return null;
        }

        var parameters = new DialogParameters<MeetingDialog>
        {
            { d => d.GroupId, _groupId },
            { d => d.People, _people },
            { d => d.Existing, existing },
            { d => d.IncludeByDefault, existing == null ? _me?.Id : null }
        };
        if (range != null)
        {
            parameters.Add(d => d.Date, range.Date);
            parameters.Add(d => d.Start, range.Start);
            parameters.Add(d => d.End, range.End);
        }

        _popupOpen = true;
        try
        {
            IDialogReference dialog = await DialogService.ShowAsync<MeetingDialog>(null, parameters,
                new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Medium });
            DialogResult? result = await dialog.Result;
            return result is { Canceled: false, Data: MeetingDialogResult choice } ? choice : null;
        }
        finally
        {
            _popupOpen = false;
        }
    }

    private async Task AfterChangeAsync(Result result, string successMessage)
    {
        Snackbar.Add(result.Success ? successMessage : result.Error, result.Success ? Severity.Success : Severity.Error);
        await LoadWeekAsync();
    }

    // ---------- clicking a block ----------

    private Task ShowDetailsAsync(CalendarItem item) => item.Tag switch
    {
        Meeting m => ShowMeetingAsync(m),
        ShiftOccurrence s when _people.FirstOrDefault(p => p.Id == s.EmployeeId) is Employee person => ShowShiftAsync(person, s),
        _ => Task.CompletedTask
    };

    // Meetings you can change open the edit pop-up; others show read-only details
    private Task ShowMeetingAsync(Meeting m) =>
        CanEdit(m) ? EditMeetingAsync(m) : MeetingDetails.ShowAsync(DialogService, m);

    private Task ShowShiftAsync(Employee person, ShiftOccurrence s)
    {
        var lines = new List<DetailLine>
        {
            new(Icons.Material.Rounded.Event, s.Date.ToString("dddd, MMMM d")),
            new(Icons.Material.Rounded.Schedule, $"{s.StartTime:h:mm tt} – {s.EndTime:h:mm tt}  ({s.Hours:0.##} h)")
        };
        if (s.IsRecurring)
        {
            lines.Add(new(Icons.Material.Rounded.Repeat, $"Repeats every {s.Date.DayOfWeek}"));
        }

        return MeetingDetails.ShowAsync(DialogService, person.Name, ColorFor(person), lines);
    }

    // ---------- formatting ----------

    private static string ColorFor(Employee person) => PersonStyle.ColorFor(person);

    private static string FirstName(Employee e) => PersonStyle.FirstName(e.Name);

    private static string Initials(string name) => PersonStyle.Initials(name);

    /// <summary>Compact time range like "9a–12p" or "2:30–5p".</summary>
    private static string Range(TimeOnly start, TimeOnly end)
    {
        static string Short(TimeOnly t, bool withSuffix) =>
            (t.Minute == 0 ? t.ToString("%h") : t.ToString("h:mm")) + (withSuffix ? (t.Hour < 12 ? "a" : "p") : "");

        bool sameHalf = start.Hour < 12 == end.Hour < 12;
        return $"{Short(start, !sameHalf)}–{Short(end, true)}";
    }
}
