using Schedule.BlazorWebApp.Common;
using Schedule.BlazorWebApp.Services;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;
using static Schedule.BlazorWebApp.Components.Charts.HoursChart;

namespace Schedule.BlazorWebApp.Components.Pages;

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
    [Inject] private GroupContext Groups { get; set; } = default!;

    private int _groupId;
    private string _groupName = "";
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

    // ---------- chart ----------

    /// <summary>Longer than this, the chart can only show weeks (too many columns otherwise).</summary>
    private const int MaxDays = 62;

    private List<ChartSeries> _chartSeries = [];
    private List<ChartBucket> _chartBuckets = [];

    /// <summary>Show the chart as lines (the default) or stacked columns.</summary>
    private bool _lines = true;

    /// <summary>Null until someone presses By day / By week (then their choice sticks until the dates change).</summary>
    private bool? _byDayChoice;

    private int DayCount => _to.DayNumber - _from.DayNumber + 1;

    /// <summary>Up to two weeks shows each day; longer shows each week.</summary>
    private bool ByDay => DayCount <= MaxDays && (_byDayChoice ?? DayCount <= 14);

    private string RangeLabel => _from.Year == _to.Year
        ? $"{_from:MMM d} – {_to:MMM d, yyyy}"
        : $"{_from:MMM d, yyyy} – {_to:MMM d, yyyy}";

    protected override async Task OnInitializedAsync()
    {
        _today = DateOnly.FromDateTime(Clock.Now.DateTime);

        CurrentGroup? current = await Groups.GetAsync();
        _groupId = current?.Group.Id ?? 0;
        _groupName = current?.Group.Name ?? "";
        _staff = await EmployeeService.GetAllStaffAsync(_groupId);
        SetRangeFromPreset();
        await LoadAsync();
    }

    private void SetRangeFromPreset()
    {
        DateOnly thisWeek = ScheduleService.WeekStartOf(_today);
        DateOnly monthStart = new(_today.Year, _today.Month, 1);

        (_from, _to) = _preset switch
        {
            RangePreset.ThisWeek => (thisWeek, WorkWeek.LastDay(thisWeek)),
            RangePreset.LastWeek => (thisWeek.AddDays(-7), WorkWeek.LastDay(thisWeek.AddDays(-7))),
            RangePreset.Last4Weeks => (thisWeek.AddDays(-21), WorkWeek.LastDay(thisWeek)),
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
        _report = await ReportService.GetAsync(_groupId, _from, _to, _personId);
        BuildChart();
        _loading = false;
    }

    // ---------- filters ----------

    private async Task PresetChangedAsync(RangePreset preset)
    {
        _byDayChoice = null;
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
        _byDayChoice = null;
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

    private void SetByDay(bool byDay)
    {
        _byDayChoice = byDay;
        BuildChart();
    }

    /// <summary>Turns the report into chart columns: each day or each week, with everyone's hours in it.</summary>
    private void BuildChart()
    {
        if (_report == null)
        {
            return;
        }

        // Everyone in the report, in the same order as the table; their colour goes with them
        _chartSeries = _report.People
            .Select(p => new ChartSeries(p.Employee.Id, p.Employee.Name, PersonStyle.ColorFor(p.Employee)))
            .ToList();
        var inReport = _chartSeries.Select(s => s.Id).ToHashSet();

        if (ByDay)
        {
            _chartBuckets = Enumerable.Range(0, DayCount)
                .Select(i => _report.From.AddDays(i))
                .Where(WorkWeek.IsWorkDay) // Monday to Friday only
                .Select(day => new ChartBucket(
                    day.ToString("ddd"),
                    day.ToString("MMM d"),
                    day.ToString("dddd, MMMM d"),
                    _report.Shifts
                        .Where(s => s.Date == day && inReport.Contains(s.EmployeeId))
                        .GroupBy(s => s.EmployeeId)
                        .ToDictionary(g => g.Key, g => g.Sum(s => s.Hours))))
                .ToList();
        }
        else
        {
            _chartBuckets = _report.Weeks
                .Select(week => new ChartBucket(
                    week.ToString("MMM d"),
                    $"to {WorkWeek.LastDay(week):MMM d}",
                    $"Week of {week:MMMM d}",
                    _report.People.ToDictionary(p => p.Employee.Id, p => p.HoursByWeek.GetValueOrDefault(week))))
                .ToList();
        }
    }

    // ---------- actions ----------

    // ---------- day reports ----------

    /// <summary>Which day reports to list: All, or Missing (not sent).</summary>
    private string _reportFilter = "All";

    private IEnumerable<DayReportRow> FilteredDayReports => (_report?.DayReports ?? []).Where(r => _reportFilter switch
    {
        "Missing" => r.Status is DayReportStatus.Missing or DayReportStatus.Due,
        _ => true
    });

    private int Count(DayReportStatus status) => _report?.DayReports.Count(r => r.Status == status) ?? 0;

    /// <summary>Each person: how many of their days (not counting today, if it's still due) have a report.</summary>
    private IEnumerable<(Employee Employee, string Name, int Sent, int Days)> DayReportPeople =>
        (_report?.DayReports ?? [])
            .Where(r => r.Status != DayReportStatus.Due)
            .GroupBy(r => r.Employee.Id)
            .Select(g => (g.First().Employee, g.First().Employee.Name, g.Count(r => r.Report != null), g.Count()))
            .OrderBy(p => p.Name);

    private static string StatusClass(DayReportStatus s) => s switch
    {
        DayReportStatus.Sent => "ok",
        DayReportStatus.Missing => "missing",
        _ => "due"
    };

    private static string StatusText(DayReportStatus s) => s switch
    {
        DayReportStatus.Sent => "Sent",
        DayReportStatus.Missing => "Not sent",
        _ => "Due today"
    };

    /// <summary>The whole report, in a pop-up.</summary>
    private Task ShowDayReportAsync(DayReportRow r)
    {
        if (r.Report == null)
        {
            return Task.CompletedTask;
        }

        var lines = new List<Schedule.BlazorWebApp.Components.Dialogs.DetailsDialog.DetailLine>
        {
            new(Icons.Material.Rounded.Event, r.Date.ToString("dddd, MMMM d")),
            new(Icons.Material.Rounded.Send, $"Sent {r.Report.SubmittedOn:dddd, MMM d 'at' h:mm tt}")
        };
        lines.AddRange(DayReportService.Lines(r.Report.Text).Select(l => new Schedule.BlazorWebApp.Components.Dialogs.DetailsDialog.DetailLine(Icons.Material.Rounded.ChevronRight, l)));
        // The Tasks cards they worked on that day
        lines.AddRange(r.Report.Cards.Where(c => c.TaskCard != null)
            .Select(c => new Schedule.BlazorWebApp.Components.Dialogs.DetailsDialog.DetailLine(Icons.Material.Rounded.ViewKanban, $"Worked on: {c.TaskCard.Title}")));

        return Schedule.BlazorWebApp.Components.Dialogs.MeetingDetails.ShowAsync(DialogService,
            $"{r.Employee.Name}'s day report", PersonStyle.ColorFor(r.Employee), lines);
    }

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
            byte[] file = Exporter.ToExcel(_report, _groupName);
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
