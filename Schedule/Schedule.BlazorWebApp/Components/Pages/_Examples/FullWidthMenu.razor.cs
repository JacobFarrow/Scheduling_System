using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Pages._Examples;

public partial class FullWidthMenu : ComponentBase
{
    private List<Project> _projects = [];

    protected override void OnInitialized()
    {
        _projects =
        [
            new() { Id = "P-001", Name = "Phoenix Initiative", Lead = "Dr. Evelyn Reed", Status = "Active", StartDate = new DateTime(2023, 1, 15), DueDate = new DateTime(2024, 6, 30), Budget = 2500000, TeamSize = 12, Client = "Global Dynamics", Priority = "High" },
            new() { Id = "P-002", Name = "Project Chimera", Lead = "Alex Chen", Status = "Active", StartDate = new DateTime(2023, 3, 1), DueDate = new DateTime(2024, 9, 15), Budget = 1800000, TeamSize = 8, Client = "Innovate Corp", Priority = "High" },
            new() { Id = "P-003", Name = "Odyssey Framework", Lead = "Maria Garcia", Status = "Pending", StartDate = new DateTime(2023, 8, 20), DueDate = new DateTime(2025, 1, 20), Budget = 3200000, TeamSize = 15, Client = "Future Systems", Priority = "Medium" },
            new() { Id = "P-004", Name = "Quantum Leap", Lead = "Ben Carter", Status = "Inactive", StartDate = new DateTime(2022, 5, 10), DueDate = new DateTime(2023, 5, 9), Budget = 950000, TeamSize = 6, Client = "Stark Industries", Priority = "Low" },
            new() { Id = "P-005", Name = "Project Titan", Lead = "Samantha Ives", Status = "Active", StartDate = new DateTime(2024, 2, 1), DueDate = new DateTime(2025, 12, 31), Budget = 5500000, TeamSize = 25, Client = "Wayne Enterprises", Priority = "Critical" },
            new() { Id = "P-006", Name = "Helios Project", Lead = "Kenji Tanaka", Status = "Pending", StartDate = new DateTime(2024, 5, 1), DueDate = new DateTime(2025, 5, 1), Budget = 1200000, TeamSize = 7, Client = "Cyberdyne Systems", Priority = "Medium" }
        ];
    }

    private static string GetStatusClass(string status) => status.ToLower() switch
    {
        "active" => "status-active",
        "inactive" => "status-inactive",
        "pending" => "status-pending",
        _ => ""
    };

    public class Project
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Lead { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime DueDate { get; set; }
        public decimal Budget { get; set; }
        public int TeamSize { get; set; }
        public string Client { get; set; } = "";
        public string Priority { get; set; } = "";
    }
}
