using MudBlazor;

namespace Byui.Schedule.BlazorWebApp.Common;

/// <summary>
/// The app's colours and shapes for MudBlazor components. Change the colours here to restyle every page.
/// </summary>
public static class AppTheme
{
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#006EB6",     // BYU-I blue
            Secondary = "#64748B",   // slate grey for secondary text/buttons
            Tertiary = "#7C3AED",    // purple, used for repeating shifts
            Background = "#F8FAFC",
            Surface = "#FFFFFF",
            AppbarBackground = "#006EB6",
            TextPrimary = "#0F172A",
            TextSecondary = "#64748B",
            LinesDefault = "#E2E8F0",
        },
        Typography = new Typography
        {
            // Normal-case buttons ("Add hours", not "ADD HOURS") look cleaner and more modern
            Button = new ButtonTypography { TextTransform = "none", FontWeight = "600" }
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "10px"
        }
    };
}
