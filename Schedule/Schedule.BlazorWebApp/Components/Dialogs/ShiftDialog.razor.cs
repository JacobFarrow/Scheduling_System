using Schedule.BlazorWebApp.Common;
using Schedule.Core.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Schedule.BlazorWebApp.Components.Dialogs;

public enum ShiftDialogAction
{
    Save,
    Delete
}

/// <summary>What the person chose in the <see cref="ShiftDialog"/>.</summary>
public record ShiftDialogResult(
    ShiftDialogAction Action,
    DateOnly Date,
    TimeOnly Start,
    TimeOnly End,
    bool IsRecurring,
    ChangeScope Scope)
{
    /// <summary>Every day to add the hours on (the picked day plus any other days of that week), in order.</summary>
    public IReadOnlyList<DateOnly> Days { get; init; } = [Date];
}

public partial class ShiftDialog : ComponentBase
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter] public DateOnly Date { get; set; }
    [Parameter] public TimeOnly Start { get; set; }
    [Parameter] public TimeOnly End { get; set; }
    [Parameter] public bool IsRecurring { get; set; }

    /// <summary>True when editing a block that already exists (shows Delete).</summary>
    [Parameter] public bool IsExisting { get; set; }

    /// <summary>True when the existing block repeats weekly (shows "this week / following weeks").</summary>
    [Parameter] public bool WasRecurring { get; set; }

    // MudBlazor pickers use DateTime? and TimeSpan?, so we copy the values in and out
    private DateTime? _date;
    private TimeSpan? _start;
    private TimeSpan? _end;
    private bool _recurring;
    private ChangeScope _scope = ChangeScope.ThisWeekOnly;
    private string? _error;

    // Other weekdays picked for new hours (the day in the date box is always included)
    private readonly HashSet<DayOfWeek> _alsoOn = new();

    private DateOnly? PickedDate => _date is DateTime d ? DateOnly.FromDateTime(d) : null;

    /// <summary>Monday to Friday of the week of the picked day.</summary>
    private IEnumerable<DateOnly> WeekDays
    {
        get
        {
            DateOnly day = PickedDate ?? Date;
            DateOnly monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
            return WorkWeek.DaysOf(monday);
        }
    }

    private bool IsPicked(DateOnly day) => day == PickedDate || _alsoOn.Contains(day.DayOfWeek);

    private void ToggleDay(DateOnly day)
    {
        if (!_alsoOn.Remove(day.DayOfWeek))
        {
            _alsoOn.Add(day.DayOfWeek);
        }
    }

    private List<DateOnly> ChosenDays => WeekDays.Where(IsPicked).ToList();

    /// <summary>"Monday", "Monday and Wednesday", "Monday, Wednesday and Friday".</summary>
    private string DayNames
    {
        get
        {
            List<string> names = ChosenDays.Select(d => d.DayOfWeek.ToString()).ToList();
            return names.Count <= 1 ? string.Join("", names) : string.Join(", ", names[..^1]) + " and " + names[^1];
        }
    }

    private double? Hours => _start is TimeSpan s && _end is TimeSpan e ? (e - s).TotalHours : null;

    protected override void OnInitialized()
    {
        _date = Date.ToDateTime(TimeOnly.MinValue);
        _start = Start.ToTimeSpan();
        _end = End.ToTimeSpan();
        _recurring = IsRecurring;
    }

    private void Save()
    {
        if (_date == null || _start == null || _end == null)
        {
            _error = "Choose a day, a start time and an end time.";
            return;
        }

        if (_end <= _start)
        {
            _error = "End time must be after the start time.";
            return;
        }

        MudDialog.Close(DialogResult.Ok(new ShiftDialogResult(
            ShiftDialogAction.Save,
            DateOnly.FromDateTime(_date.Value),
            TimeOnly.FromTimeSpan(_start.Value),
            TimeOnly.FromTimeSpan(_end.Value),
            _recurring,
            _scope)
        {
            Days = IsExisting ? [DateOnly.FromDateTime(_date.Value)] : ChosenDays
        }));
    }

    private void Delete() =>
        MudDialog.Close(DialogResult.Ok(new ShiftDialogResult(
            ShiftDialogAction.Delete, Date, Start, End, IsRecurring, _scope)));

    private void Cancel() => MudDialog.Cancel();
}
