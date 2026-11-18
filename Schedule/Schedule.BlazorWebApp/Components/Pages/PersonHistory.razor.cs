using Schedule.BlazorWebApp.Common;
using Schedule.BlazorWebApp.Services;
using Schedule.BlazorWebApp.Components.Calendar;
using Schedule.BlazorWebApp.Components.Dialogs;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using DetailLine = Schedule.BlazorWebApp.Components.Dialogs.DetailsDialog.DetailLine;

namespace Schedule.BlazorWebApp.Components.Pages;

/// <summary>
/// Bosses: one person's past (or future) weeks on the calendar, with their hours and meetings.
/// </summary>
public partial class PersonHistory : ComponentBase
{
    [Inject] private EmployeeService EmployeeService { get; set; } = default!;
    [Inject] private ScheduleService ScheduleService { get; set; } = default!;
    [Inject] private MeetingService MeetingService { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IClock Clock { get; set; } = default!;
    [Inject] private GroupContext Groups { get; set; } = default!;

    [Parameter] public int EmployeeId { get; set; }

    private int _groupId;

    /// <summary>Which week to start on, e.g. ?week=2026-11-02</summary>
    [SupplyParameterFromQuery(Name = "week")] public string? Week { get; set; }

    private DateOnly _today;
    private DateOnly _weekStart;
    private Employee? _person;
    private bool _notFound;
    private List<Employee> _staff = [];
    private List<CalendarItem> _items = [];

    private DateOnly ThisWeekStart => ScheduleService.WeekStartOf(_today);

    private double WeekHours => _items.Where(i => i.Kind != CalendarItemKind.Meeting).Sum(i => i.Hours);

    private string MeetingCountLabel
    {
        get
        {
            int count = _items.Count(i => i.Kind == CalendarItemKind.Meeting);
            return count == 1 ? "1 meeting" : $"{count} meetings";
        }
    }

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
        _today = DateOnly.FromDateTime(Clock.Now.DateTime);
        _groupId = (await Groups.GetAsync())?.Group.Id ?? 0;
        _staff = await EmployeeService.GetAllStaffAsync(_groupId);
    }

    // Runs on first load and whenever the person or ?week= in the address changes
    protected override async Task OnParametersSetAsync()
    {
        _weekStart = DateOnly.TryParse(Week, out DateOnly w) ? ScheduleService.WeekStartOf(w) : ThisWeekStart;

        // Only people in your current group (someone from another group counts as "not found")
        _person = await EmployeeService.GetAsync(_groupId, EmployeeId);
        _notFound = _person == null;
        if (!_notFound)
        {
            await LoadWeekAsync();
        }
    }

    private async Task LoadWeekAsync()
    {
        List<ShiftOccurrence> shifts = await ScheduleService.GetWeekAsync(EmployeeId, _weekStart);
        List<Meeting> meetings = await MeetingService.GetWeekAsync(_groupId, _weekStart, EmployeeId);
        string color = _person != null ? PersonStyle.ColorFor(_person) : PersonStyle.AutoColorFor(EmployeeId);

        _items = shifts.Select(s => new CalendarItem
            {
                Key = $"shift-{s.ShiftId}-{s.Date:yyyyMMdd}",
                Date = s.Date,
                Start = s.StartTime,
                End = s.EndTime,
                Kind = s.IsRecurring ? CalendarItemKind.RecurringShift : CalendarItemKind.Shift,
                Color = color,
                Editable = false,
                Tag = s
            })
            .Concat(meetings.Select(m => new CalendarItem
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
            }))
            .ToList();
    }

    // Changing the week updates the address too, so the browser Back button and links work
    private void ChangeWeek(int weeks) => GoToWeek(_weekStart.AddDays(7 * weeks));

    private void GoToThisWeek() => GoToWeek(ThisWeekStart);

    private void GoToWeek(DateOnly week) =>
        Navigation.NavigateTo($"reports/person/{EmployeeId}?week={week:yyyy-MM-dd}");

    private void SwitchPerson(int employeeId) =>
        Navigation.NavigateTo($"reports/person/{employeeId}?week={_weekStart:yyyy-MM-dd}");

    private Task ShowDetailsAsync(CalendarItem item)
    {
        if (item.Tag is Meeting m)
        {
            return MeetingDetails.ShowAsync(DialogService, m);
        }

        if (item.Tag is ShiftOccurrence s && _person != null)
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
            return MeetingDetails.ShowAsync(DialogService, _person.Name, PersonStyle.ColorFor(_person), lines);
        }

        return Task.CompletedTask;
    }
}
