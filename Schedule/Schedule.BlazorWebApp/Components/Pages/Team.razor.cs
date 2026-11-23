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
    [Inject] private DayReportService DayReports { get; set; } = default!;
    [Inject] private HolidayService Holidays { get; set; } = default!;
    [Inject] private TaskService TaskService { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    private TeamView _view = TeamView.Calendar;
    private DateOnly _today;
    private int _nowMinutes;
    private bool _loading = true;
    private bool _isBoss;
    private string _myUserId = "";
    private int _groupId;

    // Day, week or month, and the day / Monday / 1st being shown
    private CalendarSpan _span = CalendarSpan.Week;
    private DateOnly _anchor;

    private Employee? _me;
    private List<Employee> _people = [];
    private List<ShiftOccurrence> _shifts = [];
    private List<Meeting> _meetings = [];

    // Holidays and birthdays for the days in view
    private List<DayMarker> _markers = [];

    /// <summary>When the whole team is in at once (shaded green on the calendar).</summary>
    private List<TogetherTime> _together = [];

    // Day reports in view, by person and day (supervisors see everyone's; everyone else only their own)
    private Dictionary<(int EmployeeId, DateOnly Date), DayReport> _dayReports = [];
    private DateOnly _trackedFrom;

    // The Tasks cards each person is on in Work in progress (shown on today's and upcoming hours)
    private Dictionary<int, List<string>> _workingOn = [];
    private readonly HashSet<int> _hidden = [];
    private MeetingActions _meetingActions = default!;

    private (DateOnly From, DateOnly To) Showing => SpanDates.RangeOf(_span, _anchor);

    /// <summary>The days across the top of the calendar, roster and list: the work week, or just the one day.</summary>
    private int DayCount => _span == CalendarSpan.Day ? 1 : WorkWeek.Days;

    private IEnumerable<DateOnly> VisibleDays => Enumerable.Range(0, DayCount).Select(i => _anchor.AddDays(i));

    private IEnumerable<Employee> VisiblePeople => _people.Where(p => !_hidden.Contains(p.Id));

    /// <summary>
    /// When everyone is in, worked out a whole week at a time (so the day view counts the same people as the week).
    /// </summary>
    private async Task<List<TogetherTime>> TogetherAsync(DateOnly from, DateOnly to)
    {
        DateOnly weekFrom = ScheduleService.WeekStartOf(from), weekTo = ScheduleService.WeekStartOf(to).AddDays(6);
        List<ShiftOccurrence> weeks = weekFrom == from && weekTo == to
            ? _shifts
            : await ScheduleService.GetTeamRangeAsync(_groupId, weekFrom, weekTo);
        return Together.EveryoneInByWeek(weeks).Where(t => t.Date >= from && t.Date <= to).ToList();
    }

    private IEnumerable<ShiftOccurrence> VisibleShifts => _shifts.Where(s => !_hidden.Contains(s.EmployeeId));

    /// <summary>Everything to draw: visible people's hours, then meetings.</summary>
    private List<CalendarItem> CalendarItems
    {
        get
        {
            Dictionary<int, Employee> byId = _people.ToDictionary(p => p.Id);

            IEnumerable<CalendarItem> shifts = VisibleShifts
                .Where(s => byId.ContainsKey(s.EmployeeId))
                .Select(s => ShiftItem(s, byId[s.EmployeeId]));

            return shifts.Concat(_meetings.Select(MeetingItem.From)).ToList();
        }
    }

    protected override async Task OnInitializedAsync()
    {
        DateTimeOffset now = Clock.Now;
        _today = DateOnly.FromDateTime(now.DateTime);
        _nowMinutes = now.Hour * 60 + now.Minute;
        _anchor = SpanDates.Anchor(_span, _today);

        ClaimsPrincipal user = (await AuthState).User;
        _isBoss = (await AuthorizationService.AuthorizeAsync(user, Security.Policies.Boss)).Succeeded;
        _myUserId = ClaimsHelper.UserId(user);
        _meetingActions = new MeetingActions(DialogService, MeetingService, Snackbar) { IsBoss = _isBoss, MyUserId = _myUserId };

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
        _meetingActions.GroupId = _groupId;
        _meetingActions.Me = _me;

        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_groupId == 0)
        {
            return;
        }

        _loading = true;
        (DateOnly from, DateOnly to) = Showing;

        List<Employee> everyone = await EmployeeService.GetTeamAsync(_groupId);
        // You first, then everyone else by name
        _people = everyone.OrderBy(p => p.Id == _me?.Id ? 0 : 1).ThenBy(p => p.Name).ToList();
        _meetingActions.People = _people;

        _shifts = await ScheduleService.GetTeamRangeAsync(_groupId, from, to);
        _together = await TogetherAsync(from, to);
        _markers = DayMarker.Build(await Holidays.GetAsync(_groupId, from, to), HolidayService.Birthdays(_people, from, to));

        // Supervisors see every meeting in the group; everyone else sees the ones they're invited to or created
        _meetings = _isBoss
            ? await MeetingService.GetRangeAsync(_groupId, from, to, attendeeId: null)
            : await MeetingService.GetRangeAsync(_groupId, from, to, _me!.Id, orCreatedBy: _myUserId);

        List<DayReport> reports = _isBoss ? await DayReports.GetRangeAsync(_groupId, from, to)
            : _me != null ? await DayReports.GetRangeAsync(_groupId, from, to, _me.Id)
            : [];
        _dayReports = reports.ToDictionary(r => (r.EmployeeId, r.Date));
        // Days before the group started sending day reports aren't counted (today always is)
        _trackedFrom = await DayReports.GetFirstDateAsync(_groupId) ?? _today;
        _workingOn = (await TaskService.GetBoardAsync(_groupId))
            .Where(c => c.Column == Schedule.Core.Entities.Enums.TaskColumn.InProgress)
            .SelectMany(c => c.People.Select(p => (p.EmployeeId, c.Title)))
            .GroupBy(x => x.EmployeeId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Title).ToList());

        _loading = false;
    }

    // ---------- toolbar ----------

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
        if (_view == TeamView.Roster)
        {
            _view = TeamView.Calendar;
        }
        await LoadAsync();
    }

    private void TogglePerson(int employeeId)
    {
        if (!_hidden.Remove(employeeId))
        {
            _hidden.Add(employeeId);
        }
    }

    // ---------- calendar, roster or list ----------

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

    // ---------- meetings ----------

    /// <summary>The "+" on a day in the list view: a new meeting that day, 10–11 to start with.</summary>
    private Task NewMeetingOnDayAsync(DateOnly day) =>
        NewMeetingAsync(new CalendarRange(day, new TimeOnly(10, 0), new TimeOnly(11, 0)));

    private Task NewMeetingFromButton()
    {
        (DateOnly from, DateOnly to) = Showing;
        DateOnly day = _today >= from && _today <= to && WorkWeek.IsWorkDay(_today) ? _today : _anchor;
        if (_span == CalendarSpan.Month && !(_today >= from && _today <= to))
        {
            day = SpanDates.Anchor(CalendarSpan.Day, _anchor); // the first work day of that month
        }
        return NewMeetingAsync(new CalendarRange(day, new TimeOnly(10, 0), new TimeOnly(11, 0)));
    }

    /// <summary>Drag on the calendar (or press New meeting) to create a meeting.</summary>
    private async Task NewMeetingAsync(CalendarRange range)
    {
        if (await _meetingActions.CreateAsync(range))
        {
            await LoadAsync();
        }
    }

    // ---------- clicking a block ----------

    private Task ShowDetailsAsync(CalendarItem item) => item.Tag switch
    {
        Meeting m => ShowMeetingAsync(m),
        ShiftOccurrence s when _people.FirstOrDefault(p => p.Id == s.EmployeeId) is Employee person => ShowShiftAsync(person, s),
        _ => Task.CompletedTask
    };

    // Meetings you can change open the edit pop-up; others show read-only details
    private async Task ShowMeetingAsync(Meeting m)
    {
        if (await _meetingActions.OpenAsync(m))
        {
            await LoadAsync();
        }
    }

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

        // What they did that day (supervisors, or your own)
        if (ReportFor(person.Id, s.Date) is { } report)
        {
            lines.Add(new(Icons.Material.Rounded.Checklist, report.Status switch
            {
                DayReportStatus.Sent => $"Day report sent {report.SubmittedOn:ddd, MMM d 'at' h:mm tt}",
                DayReportStatus.Missing => "No day report sent",
                _ => "Day report not sent yet"
            }));
            foreach (string line in DayReportService.Lines(report.Text))
            {
                lines.Add(new(Icons.Material.Rounded.ChevronRight, line));
            }
        }

        return MeetingDetails.ShowAsync(DialogService, person.Name, ColorFor(person), lines);
    }

    /// <summary>Someone's hours as a block, with that day's report for the hover card (if you're allowed to see it).</summary>
    private CalendarItem ShiftItem(ShiftOccurrence s, Employee person) =>
        MeetingItem.Shift(s, person, inTheirColour: true, editable: false, dayReport: ReportFor(person.Id, s.Date),
            workingOn: s.Date >= _today ? _workingOn.GetValueOrDefault(person.Id) : null);

    /// <summary>Supervisors see everyone's day reports; everyone else only their own.</summary>
    private DayReportInfo? ReportFor(int employeeId, DateOnly date) =>
        _isBoss || employeeId == _me?.Id
            ? DayReportInfo.For(date, _dayReports.GetValueOrDefault((employeeId, date)), _today, _trackedFrom)
            : null;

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
