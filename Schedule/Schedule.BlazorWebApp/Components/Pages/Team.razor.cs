using System.Security.Claims;
using Byui.Schedule.BlazorWebApp.Common;
using Byui.Schedule.BlazorWebApp.Components.Calendar;
using Byui.Schedule.BlazorWebApp.Components.Pages.Shifts;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Entities.Enums;
using Byui.Schedule.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;
using DetailLine = Byui.Schedule.BlazorWebApp.Components.Pages.Shifts.DetailsDialog.DetailLine;

namespace Byui.Schedule.BlazorWebApp.Components.Pages;

public enum TeamView
{
    Calendar,
    Roster
}

public partial class Team : ComponentBase
{
    [Inject] private EmployeeService EmployeeService { get; set; } = default!;
    [Inject] private ScheduleService ScheduleService { get; set; } = default!;
    [Inject] private MeetingService MeetingService { get; set; } = default!;
    [Inject] private IAuthorizationService AuthorizationService { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private IClock Clock { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    // One colour per person, picked by their Id so it stays the same every week
    private static readonly string[] PersonColors =
    [
        "#0EA5E9", "#8B5CF6", "#10B981", "#F43F5E", "#F59E0B",
        "#6366F1", "#14B8A6", "#EC4899", "#84CC16", "#EF4444"
    ];

    private TeamView _view = TeamView.Calendar;
    private DateOnly _today;
    private int _nowMinutes;
    private DateOnly _weekStart;
    private bool _loading = true;
    private bool _isBoss;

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
            DateOnly end = _weekStart.AddDays(6);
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
                    Color = ColorFor(s.EmployeeId),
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
        DateTimeOffset now = Clock.RexburgNow;
        _today = DateOnly.FromDateTime(now.DateTime);
        _nowMinutes = now.Hour * 60 + now.Minute;
        _weekStart = ThisWeekStart;

        ClaimsPrincipal user = (await AuthState).User;
        _isBoss = (await AuthorizationService.AuthorizeAsync(user, Security.Policies.Boss)).Succeeded;

        string inumber = ClaimsHelper.ExtractInumber(user.Claims);
        if (!string.IsNullOrWhiteSpace(inumber))
        {
            _me = await EmployeeService.GetOrCreateAsync(inumber, ClaimsHelper.ExtractName(user.Claims));
        }

        await LoadWeekAsync();
    }

    private async Task LoadWeekAsync()
    {
        _loading = true;

        List<Employee> everyone = await EmployeeService.GetActiveAsync();
        // You first, then everyone else by name
        _people = everyone.OrderBy(p => p.Id == _me?.Id ? 0 : 1).ThenBy(p => p.Name).ToList();

        _shifts = await ScheduleService.GetTeamWeekAsync(_weekStart);

        // Bosses see every meeting; everyone else sees only meetings they're invited to
        if (_isBoss)
        {
            _meetings = await MeetingService.GetWeekAsync(_weekStart, attendeeId: null);
        }
        else if (_me != null)
        {
            _meetings = await MeetingService.GetWeekAsync(_weekStart, _me.Id);
        }
        else
        {
            _meetings = [];
        }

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

    // ---------- details pop-ups ----------

    private Task ShowDetailsAsync(CalendarItem item) => item.Tag switch
    {
        Meeting m => ShowMeetingAsync(m),
        ShiftOccurrence s when _people.FirstOrDefault(p => p.Id == s.EmployeeId) is Employee person => ShowShiftAsync(person, s),
        _ => Task.CompletedTask
    };

    private Task ShowShiftAsync(Employee person, ShiftOccurrence s)
    {
        var lines = new List<DetailLine>
        {
            new(Icons.Material.Rounded.Event, s.Date.ToString("dddd, MMMM d")),
            new(Icons.Material.Rounded.Schedule, $"{Long(s.StartTime)} – {Long(s.EndTime)}  ({s.Hours:0.##} h)")
        };
        if (s.IsRecurring)
        {
            lines.Add(new(Icons.Material.Rounded.Repeat, $"Repeats every {s.Date.DayOfWeek}"));
        }

        return ShowDialogAsync(person.Name, ColorFor(person.Id), lines);
    }

    private Task ShowMeetingAsync(Meeting m)
    {
        var lines = new List<DetailLine>
        {
            new(Icons.Material.Rounded.Event, m.Date.ToString("dddd, MMMM d")),
            new(Icons.Material.Rounded.Schedule, $"{Long(m.StartTime)} – {Long(m.EndTime)}")
        };
        if (!string.IsNullOrWhiteSpace(m.Location))
        {
            lines.Add(new(Icons.Material.Rounded.Place, m.Location));
        }
        if (!string.IsNullOrWhiteSpace(m.Description))
        {
            lines.Add(new(Icons.Material.Rounded.Notes, m.Description));
        }
        lines.Add(new(Icons.Material.Rounded.Groups,
            string.Join(", ", m.Attendees.Select(a => a.Employee?.Name).Where(n => n != null).OrderBy(n => n))));

        string title = m.Type == MeetingType.Event ? $"{m.Title} (event)" : m.Title;
        return ShowDialogAsync(title, "#F59E0B", lines);
    }

    private async Task ShowDialogAsync(string title, string color, List<DetailLine> lines)
    {
        var parameters = new DialogParameters<DetailsDialog>
        {
            { d => d.Title, title },
            { d => d.Color, color },
            { d => d.Lines, lines }
        };
        await DialogService.ShowAsync<DetailsDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
    }

    // ---------- formatting ----------

    private static string ColorFor(int employeeId) => PersonColors[employeeId % PersonColors.Length];

    private static string FirstName(Employee e) => e.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? e.Name;

    private static string Initials(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));

    /// <summary>Compact time range like "9a–12p" or "2:30–5p".</summary>
    private static string Range(TimeOnly start, TimeOnly end)
    {
        static string Short(TimeOnly t, bool withSuffix) =>
            (t.Minute == 0 ? t.ToString("%h") : t.ToString("h:mm")) + (withSuffix ? (t.Hour < 12 ? "a" : "p") : "");

        bool sameHalf = start.Hour < 12 == end.Hour < 12;
        return $"{Short(start, !sameHalf)}–{Short(end, true)}";
    }

    private static string Long(TimeOnly t) => t.ToString("h:mm tt");
}
