using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Schedule.BlazorWebApp.Components.Dialogs;

public enum MeetingDialogAction
{
    Save,
    Delete
}

public record MeetingDialogResult(MeetingDialogAction Action, MeetingInput Input);

public partial class MeetingDialog : ComponentBase
{
    [Inject] private ScheduleService ScheduleService { get; set; } = default!;
    [Inject] private LocationService LocationService { get; set; } = default!;

    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;

    /// <summary>The group the meeting is in.</summary>
    [Parameter] public int GroupId { get; set; }

    /// <summary>Everyone who could be invited.</summary>
    [Parameter] public List<Employee> People { get; set; } = [];

    /// <summary>The meeting being edited, or null for a new one.</summary>
    [Parameter] public Meeting? Existing { get; set; }

    // Starting values for a new meeting
    [Parameter] public DateOnly Date { get; set; }
    [Parameter] public TimeOnly Start { get; set; } = new(10, 0);
    [Parameter] public TimeOnly End { get; set; } = new(11, 0);

    /// <summary>Someone to tick straight away on a new meeting (the person creating it).</summary>
    [Parameter] public int? IncludeByDefault { get; set; }

    private bool IsExisting => Existing != null;

    private string _title = "";
    private string _location = "";
    private string _description = "";
    private MeetingType _type = MeetingType.Meeting;
    private DateTime? _date;
    private TimeSpan? _start;
    private TimeSpan? _end;
    private HashSet<int> _selected = [];
    private Dictionary<int, Availability> _availability = [];
    private string? _error;
    private List<string> _savedLocations = [];

    protected override async Task OnInitializedAsync()
    {
        _savedLocations = (await LocationService.GetAsync(GroupId)).Select(l => l.Name).ToList();

        if (Existing != null)
        {
            _title = Existing.Title;
            _location = Existing.Location ?? "";
            _description = Existing.Description ?? "";
            _type = Existing.Type;
            _date = Existing.Date.ToDateTime(TimeOnly.MinValue);
            _start = Existing.StartTime.ToTimeSpan();
            _end = Existing.EndTime.ToTimeSpan();
            _selected = Existing.Attendees.Select(a => a.EmployeeId).ToHashSet();
        }
        else
        {
            _date = Date.ToDateTime(TimeOnly.MinValue);
            _start = Start.ToTimeSpan();
            _end = End.ToTimeSpan();
            if (IncludeByDefault is int me)
            {
                _selected.Add(me);
            }
        }

        await RefreshAvailabilityAsync();
    }

    /// <summary>
    /// The saved places that match what's typed (all of them when the box is empty or shows a saved place).
    /// Whatever is typed is kept even if it isn't on the list.
    /// </summary>
    private Task<IEnumerable<string>> SearchLocationsAsync(string? typed, CancellationToken cancellationToken)
    {
        bool showAll = string.IsNullOrWhiteSpace(typed) ||
                       _savedLocations.Contains(typed.Trim(), StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> matches = showAll
            ? _savedLocations
            : _savedLocations.Where(l => l.Contains(typed!.Trim(), StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(matches);
    }

    /// <summary>Works out who's working at the chosen day and time (re-run whenever they change).</summary>
    private async Task RefreshAvailabilityAsync()
    {
        if (_date is DateTime d && _start is TimeSpan s && _end is TimeSpan e && e > s)
        {
            _availability = await ScheduleService.GetAvailabilityAsync(GroupId,
                DateOnly.FromDateTime(d), TimeOnly.FromTimeSpan(s), TimeOnly.FromTimeSpan(e));
        }
        else
        {
            _availability = [];
        }
    }

    private void Toggle(int employeeId)
    {
        if (!_selected.Remove(employeeId))
        {
            _selected.Add(employeeId);
        }
    }

    private void SelectEveryone() => _selected = People.Select(p => p.Id).ToHashSet();

    private void SelectWorking() =>
        _selected = People.Where(p => _availability.GetValueOrDefault(p.Id, Availability.NotScheduled) == Availability.Working)
            .Select(p => p.Id).ToHashSet();

    private void Save()
    {
        _error = null;

        if (string.IsNullOrWhiteSpace(_title))
        {
            _error = "Give the meeting a title.";
        }
        else if (_date == null || _start == null || _end == null)
        {
            _error = "Choose a day, a start time and an end time.";
        }
        else if (_end <= _start)
        {
            _error = "End time must be after the start time.";
        }
        else if (!People.Any(p => _selected.Contains(p.Id)))
        {
            _error = "Invite at least one person.";
        }

        if (_error != null)
        {
            return;
        }

        MudDialog.Close(DialogResult.Ok(new MeetingDialogResult(MeetingDialogAction.Save, BuildInput())));
    }

    private void Delete() =>
        MudDialog.Close(DialogResult.Ok(new MeetingDialogResult(MeetingDialogAction.Delete, BuildInput())));

    private void Cancel() => MudDialog.Cancel();

    private MeetingInput BuildInput() => new(
        _title,
        _description,
        _location,
        _type,
        DateOnly.FromDateTime(_date ?? DateTime.Today),
        TimeOnly.FromTimeSpan(_start ?? TimeSpan.Zero),
        TimeOnly.FromTimeSpan(_end ?? TimeSpan.Zero),
        _selected.ToList());
}
