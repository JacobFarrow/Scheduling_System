using System.ComponentModel.DataAnnotations;

namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// App settings read from appsettings.json (and appsettings.{Environment}.json).
/// </summary>
public class Settings
{
    /// <summary>The name shown in the header and browser tab.</summary>
    [Required] public string AppTitle { get; set; } = "Team Schedule";

    /// <summary>Optional smaller line under the title, e.g. your department's name.</summary>
    public string? AppSubtitle { get; set; }
}
