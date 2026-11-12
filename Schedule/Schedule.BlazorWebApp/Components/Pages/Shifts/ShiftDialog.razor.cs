using Byui.Schedule.Core.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Byui.Schedule.BlazorWebApp.Components.Pages.Shifts;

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
    ChangeScope Scope);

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
            _scope)));
    }

    private void Delete() =>
        MudDialog.Close(DialogResult.Ok(new ShiftDialogResult(
            ShiftDialogAction.Delete, Date, Start, End, IsRecurring, _scope)));

    private void Cancel() => MudDialog.Cancel();
}
