using System.Security.Claims;
using Byui.Schedule.BlazorWebApp.Common;
using Byui.Schedule.BlazorWebApp.Services;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;

namespace Byui.Schedule.BlazorWebApp.Components.Pages;

public enum RangePreset
{
    ThisWeek,
    LastWeek,
    Last4Weeks,
    ThisMonth,
    LastMonth,
    Custom
}

public partial class Reports : ComponentBase
{
    [Inject] private ReportService ReportService { get; set; } = default!;
    [Inject] private EmployeeService EmployeeService { get; set; } = default!;
    [Inject] private ReportExporter Exporter { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private IClock Clock { get; set; } = default!;
    [Inject] private ILogger<Reports> Logger { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    private DateOnly _today;
    private RangePreset _preset = RangePreset.Last4Weeks;
    private DateRange _customRange = new();
    private int? _personId;
    private DateOnly _from;
    private DateOnly _to;

    private List<Employee> _staff = [];
    private HoursReport? _report;
    private bool _loading = true;
    private bool _downloading;

    private string RangeLabel => _from.Year == _to.Year
        ? $"{_from:MMM d} – {_to:MMM d, yyyy}"
        : $"{_from:MMM d, yyyy} – {_to:MMM d, yyyy}";

    protected override async Task OnInitializedAsync()
    {
        _today = DateOnly.FromDateTime(Clock.RexburgNow.DateTime);

        // Make sure the boss viewing this is marked as a boss, so they're never counted as staff
        ClaimsPrincipal user = (await AuthState).User;
        string inumber = ClaimsHelper.ExtractInumber(user.Claims);
        if (!string.IsNullOrWhiteSpace(inumber))
        {
            await EmployeeService.GetOrCreateAsync(inumber, ClaimsHelper.ExtractName(user.Claims), isBoss: true);
        }

        _staff = await EmployeeService.GetAllStaffAsync();
        SetRangeFromPreset();
        await LoadAsync();
    }

    private void SetRangeFromPreset()
    {
        DateOnly thisWeek = ScheduleService.WeekStartOf(_today);
        DateOnly monthStart = new(_today.Year, _today.Month, 1);

        (_from, _to) = _preset switch
        {
            RangePreset.ThisWeek => (thisWeek, thisWeek.AddDays(6)),
            RangePreset.LastWeek => (thisWeek.AddDays(-7), thisWeek.AddDays(-1)),
            RangePreset.Last4Weeks => (thisWeek.AddDays(-21), thisWeek.AddDays(6)),
            RangePreset.ThisMonth => (monthStart, monthStart.AddMonths(1).AddDays(-1)),
            RangePreset.LastMonth => (monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            _ => (_from, _to)
        };

        if (_preset == RangePreset.Custom && _customRange.Start is DateTime s && _customRange.End is DateTime e)
        {
            (_from, _to) = (DateOnly.FromDateTime(s), DateOnly.FromDateTime(e));
        }
    }

    private async Task LoadAsync()
    {
        _loading = true;
        _report = await ReportService.GetAsync(_from, _to, _personId);
        _loading = false;
    }

    // ---------- filters ----------

    private async Task PresetChangedAsync(RangePreset preset)
    {
        if (preset == RangePreset.Custom)
        {
            // Start the custom picker on whatever dates were showing
            _customRange = new DateRange(_from.ToDateTime(TimeOnly.MinValue), _to.ToDateTime(TimeOnly.MinValue));
        }
        _preset = preset;
        SetRangeFromPreset();
        await LoadAsync();
    }

    private async Task CustomRangeChangedAsync(DateRange range)
    {
        _customRange = range;
        if (range.Start == null || range.End == null)
        {
            return;
        }
        SetRangeFromPreset();
        await LoadAsync();
    }

    private async Task PersonChangedAsync(int? personId)
    {
        _personId = personId;
        await LoadAsync();
    }

    // ---------- actions ----------

    /// <summary>Opens the person's calendar history, starting on the last week of the report.</summary>
    private void OpenHistory(int employeeId)
    {
        DateOnly week = ScheduleService.WeekStartOf(_to < _today ? _to : _today);
        Navigation.NavigateTo($"reports/person/{employeeId}?week={week:yyyy-MM-dd}");
    }

    private async Task DownloadAsync()
    {
        if (_report == null)
        {
            return;
        }

        _downloading = true;
        try
        {
            byte[] file = Exporter.ToExcel(_report);
            using var stream = new MemoryStream(file);
            using var streamRef = new DotNetStreamReference(stream);

            await using IJSObjectReference module = await JS.InvokeAsync<IJSObjectReference>("import", "./js/download.js");
            await module.InvokeVoidAsync("downloadFile", ReportExporter.FileName(_report), streamRef);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Excel download failed");
            Snackbar.Add("Sorry, the download didn't work. Please try again.", Severity.Error);
        }
        finally
        {
            _downloading = false;
        }
    }

    private static string Hours(double h) => $"{h:0.##} h";
}
