using Schedule.BlazorWebApp.Components.Calendar;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using MudBlazor;

namespace Schedule.BlazorWebApp.Components.Dialogs;

/// <summary>
/// Adding, changing and deleting meetings, shared by the My Schedule and Team pages.
/// Anyone can add a meeting; supervisors can change any meeting, everyone else only the ones they created.
/// The methods return true when something changed, so the page knows to reload.
/// </summary>
public sealed class MeetingActions(IDialogService dialogs, MeetingService meetings, ISnackbar snackbar)
{
    public int GroupId { get; set; }

    /// <summary>Everyone who can be invited.</summary>
    public List<Employee> People { get; set; } = [];

    /// <summary>The person using the page (ticked by default on a new meeting).</summary>
    public Employee? Me { get; set; }

    public bool IsBoss { get; set; }

    /// <summary>The signed-in account's id (meetings remember who created them).</summary>
    public string MyUserId { get; set; } = "";

    private bool _open;

    public bool CanEdit(Meeting m) => IsBoss || m.CreatedById == MyUserId;

    /// <summary>Supervisors can change any meeting; everyone else only meetings they created.</summary>
    private string? OnlyIfCreatedBy => IsBoss ? null : MyUserId;

    /// <summary>The pop-up for a new meeting, starting at this date and time.</summary>
    public async Task<bool> CreateAsync(CalendarRange range)
    {
        if (GroupId == 0)
        {
            return false;
        }

        MeetingDialogResult? choice = await OpenDialogAsync(null, range);
        if (choice?.Action != MeetingDialogAction.Save)
        {
            return false;
        }

        return Report(await meetings.CreateAsync(GroupId, choice.Input), "Meeting created");
    }

    /// <summary>Clicking a meeting: the edit pop-up if they can change it, otherwise just its details.</summary>
    public async Task<bool> OpenAsync(Meeting meeting)
    {
        if (!CanEdit(meeting))
        {
            await MeetingDetails.ShowAsync(dialogs, meeting);
            return false;
        }

        MeetingDialogResult? choice = await OpenDialogAsync(meeting, null);
        if (choice == null)
        {
            return false;
        }

        if (choice.Action == MeetingDialogAction.Delete)
        {
            bool? confirmed = await dialogs.ShowMessageBoxAsync(
                "Delete meeting?",
                $"\"{meeting.Title}\" will be removed from everyone's calendar.",
                yesText: "Delete", cancelText: "Cancel");
            if (confirmed != true)
            {
                return false;
            }

            return Report(await meetings.DeleteAsync(GroupId, meeting.Id, OnlyIfCreatedBy), "Meeting deleted");
        }

        return Report(await meetings.UpdateAsync(GroupId, meeting.Id, choice.Input, OnlyIfCreatedBy), "Meeting updated");
    }

    private async Task<MeetingDialogResult?> OpenDialogAsync(Meeting? existing, CalendarRange? range)
    {
        if (_open)
        {
            return null;
        }

        var parameters = new DialogParameters<MeetingDialog>
        {
            { d => d.GroupId, GroupId },
            { d => d.People, People },
            { d => d.Existing, existing },
            { d => d.IncludeByDefault, existing == null ? Me?.Id : null }
        };
        if (range != null)
        {
            parameters.Add(d => d.Date, range.Date);
            parameters.Add(d => d.Start, range.Start);
            parameters.Add(d => d.End, range.End);
        }

        _open = true;
        try
        {
            IDialogReference dialog = await dialogs.ShowAsync<MeetingDialog>(null, parameters,
                new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Medium });
            DialogResult? result = await dialog.Result;
            return result is { Canceled: false, Data: MeetingDialogResult choice } ? choice : null;
        }
        finally
        {
            _open = false;
        }
    }

    private bool Report(Result result, string successMessage)
    {
        snackbar.Add(result.Success ? successMessage : result.Error, result.Success ? Severity.Success : Severity.Error);
        return true; // reload either way, so the page shows what's really saved
    }
}
