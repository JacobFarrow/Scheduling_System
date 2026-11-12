using Byui.Schedule.BlazorWebApp.Common;
using Byui.Schedule.BlazorWebApp.Components.Calendar;
using Byui.Schedule.BlazorWebApp.Components.Dialogs;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using DetailLine = Byui.Schedule.BlazorWebApp.Components.Dialogs.DetailsDialog.DetailLine;

namespace Byui.Schedule.BlazorWebApp.Components.Pages;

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

    [Parameter] public int EmployeeId { get; set; }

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
            DateOnly end = _weekStart.AddDays(6);
            return _weekStart.Month == end.Month
                ? $"{_weekStart:MMMM d} – {end.Day}, {end.Year}"
                : $"{_weekStart:MMM d} – {end:MMM d}, {end.Year}";
        }
    }

    protected override async Task OnInitializedAsync()
    {
        _today = DateOnly.FromDateTime(Clock.RexburgNow.DateTime);
        _staff = await EmployeeService.GetAllStaffAsync();
    }

    // Runs on first load and whenever the person or ?week= in the address changes
    protected override async Task OnParametersSetAsync()
    {
        _weekStart = DateOnly.TryParse(Week, out DateOnly w) ? ScheduleService.WeekStartOf(w) : ThisWeekStart;

        _person = await EmployeeService.GetAsync(EmployeeId);
        _notFound = _person == null || _person.IsBoss;
        if (!_notFound)
        {
            await LoadWeekAsync();
        }
    }

    private async Task LoadWeekAsync()
    {
        List<ShiftOccurrence> shifts = await ScheduleService.GetWeekAsync(EmployeeId, _weekStart);
        List<Meeting> meetings = await MeetingService.GetWeekAsync(_weekStart, EmployeeId);
        string color = PersonStyle.ColorFor(EmployeeId);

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
            return MeetingDetails.ShowAsync(DialogService, _person.Name, PersonStyle.ColorFor(_person.Id), lines);
        }

        return Task.CompletedTask;
    }
}
