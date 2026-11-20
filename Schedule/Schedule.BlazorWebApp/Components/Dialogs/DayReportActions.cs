using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using MudBlazor;

namespace Schedule.BlazorWebApp.Components.Dialogs;

/// <summary>Opens the day report pop-up and sends what's written (used on My Schedule and the Home page).</summary>
public sealed class DayReportActions(IDialogService dialogs, DayReportService dayReports, ISnackbar snackbar, IClock clock)
{
    /// <summary>Write (or change) someone's report for a day. Returns true if it was sent.</summary>
    public async Task<bool> OpenAsync(int employeeId, DateOnly date)
    {
        DateTimeOffset now = clock.Now;
        DayReport? existing = await dayReports.GetAsync(employeeId, date);

        var parameters = new DialogParameters<DayReportDialog>
        {
            { d => d.Date, date },
            { d => d.Today, DateOnly.FromDateTime(now.DateTime) },
            { d => d.Existing, existing }
        };
        IDialogReference dialog = await dialogs.ShowAsync<DayReportDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Medium });
        if (await dialog.Result is not { Canceled: false, Data: string text })
        {
            return false;
        }

        Result result = await dayReports.SaveAsync(employeeId, date, text, now);
        snackbar.Add(result.Success ? (existing == null ? "Day report sent" : "Day report updated") : result.Error,
            result.Success ? Severity.Success : Severity.Error);
        return result.Success;
    }
}
