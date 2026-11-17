using MudBlazor;

namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// The app's colours and shapes for MudBlazor components. Change the colours here to restyle every page.
/// </summary>
public static class AppTheme
{
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#006EB6",     // the app's blue
            Secondary = "#EC4899",   // pink, used for meetings (e.g. the New meeting button: Color.Secondary)
            SecondaryContrastText = "#FFFFFF",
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
            // Clean system fonts (Segoe UI on Windows, SF on Mac/iPhone, Roboto on Android) - nothing to download
            Default = new DefaultTypography
            {
                FontFamily = ["Inter", "Segoe UI Variable", "Segoe UI", "system-ui", "-apple-system", "Roboto", "Helvetica Neue", "Arial", "sans-serif"]
            },
            // Normal-case buttons ("Add hours", not "ADD HOURS") look cleaner and more modern
            Button = new ButtonTypography { TextTransform = "none", FontWeight = "600" }
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "10px"
        }
    };
}
