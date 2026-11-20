using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using MudBlazor;
using DayReportDialogResult = Schedule.BlazorWebApp.Components.Dialogs.DayReportDialog.DayReportDialogResult;

namespace Schedule.BlazorWebApp.Components.Dialogs;

/// <summary>Opens the day report pop-up and sends what's written (used on My Schedule and the Home page).</summary>
public sealed class DayReportActions(IDialogService dialogs, DayReportService dayReports, TaskService tasks, ISnackbar snackbar, IClock clock)
{
    /// <summary>Write (or change) someone's report for a day. Returns true if it was sent.</summary>
    public async Task<bool> OpenAsync(int employeeId, int groupId, DateOnly date)
    {
        DateTimeOffset now = clock.Now;
        DayReport? existing = await dayReports.GetAsync(employeeId, date);

        // The cards they could tick: the ones they're on now, plus any already on this report (even if finished since)
        List<TaskCard> cards = await tasks.GetCardsForPersonAsync(groupId, employeeId);
        foreach (TaskCard listed in existing?.Cards.Select(c => c.TaskCard).Where(t => t != null) ?? [])
        {
            if (cards.All(c => c.Id != listed.Id))
            {
                cards.Add(listed);
            }
        }

        var parameters = new DialogParameters<DayReportDialog>
        {
            { d => d.Date, date },
            { d => d.Today, DateOnly.FromDateTime(now.DateTime) },
            { d => d.Existing, existing },
            { d => d.Cards, cards }
        };
        IDialogReference dialog = await dialogs.ShowAsync<DayReportDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Medium });
        if (await dialog.Result is not { Canceled: false, Data: DayReportDialogResult choice })
        {
            return false;
        }

        Result result = await dayReports.SaveAsync(employeeId, date, choice.Text, now, choice.CardIds);
        snackbar.Add(result.Success ? (existing == null ? "Day report sent" : "Day report updated") : result.Error,
            result.Success ? Severity.Success : Severity.Error);
        return result.Success;
    }
}
