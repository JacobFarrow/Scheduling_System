using Byui.Schedule.BlazorWebApp.Common;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace Byui.Schedule.BlazorWebApp.Components.Pages;

public partial class MySchedule : ComponentBase
{
    [Inject] private EmployeeService EmployeeService { get; set; } = default!;
    [Inject] private ScheduleService ScheduleService { get; set; } = default!;

    // Blazor gives every page the signed-in user through this
    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    // Monday first, Sunday last
    private static readonly DayOfWeek[] DaysInOrder =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    ];

    private Employee? _employee;
    private List<DefaultShift> _shifts = [];
    private string? _loadError;

    // What's typed into the "add" boxes for each day
    private readonly Dictionary<DayOfWeek, NewBlock> _newBlocks = DaysInOrder.ToDictionary(d => d, _ => new NewBlock());

    protected override async Task OnInitializedAsync()
    {
        ClaimsPrincipal user = (await AuthState).User;
        string inumber = ClaimsHelper.ExtractInumber(user.Claims);
        string name = ClaimsHelper.ExtractName(user.Claims);

        if (string.IsNullOrWhiteSpace(inumber))
        {
            _loadError = "We couldn't find your I-Number in your login, so we can't load your schedule.";
            return;
        }

        _employee = await EmployeeService.GetOrCreateAsync(inumber, name);
        await LoadShiftsAsync();
    }

    private async Task LoadShiftsAsync()
    {
        _shifts = await ScheduleService.GetDefaultShiftsAsync(_employee!.Id);
    }

    private async Task AddAsync(DayOfWeek day)
    {
        NewBlock block = _newBlocks[day];
        block.Error = null;

        if (block.Start == null || block.End == null)
        {
            block.Error = "Enter both a start and an end time.";
            return;
        }

        Result result = await ScheduleService.AddDefaultShiftAsync(_employee!.Id, day, block.Start.Value, block.End.Value);
        if (!result.Success)
        {
            block.Error = result.Error;
            return;
        }

        // Clear the boxes and refresh the list
        block.Start = null;
        block.End = null;
        await LoadShiftsAsync();
    }

    private async Task RemoveAsync(int shiftId)
    {
        await ScheduleService.DeleteDefaultShiftAsync(_employee!.Id, shiftId);
        await LoadShiftsAsync();
    }

    private static string FormatTime(TimeOnly time) => time.ToString("h:mm tt");

    private static string FormatHours(double hours) => hours == 0 ? "" : $"{hours:0.##} h";

    private sealed class NewBlock
    {
        public TimeOnly? Start { get; set; }
        public TimeOnly? End { get; set; }
        public string? Error { get; set; }
    }
}
