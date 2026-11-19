using MudBlazor;

namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// The app's colours, font and shapes for MudBlazor components. Change them here to restyle every page.
/// (The same colours are in wwwroot/app.css as --app-* variables for our own styles.)
/// Look: bright pages, a bold navy header, the app's blue, colourful people, and a chunky friendly font.
/// </summary>
public static class AppTheme
{
    /// <summary>The deep navy of the header band.</summary>
    public const string Navy = "#0B2547";

    private static readonly string[] Font =
        ["Plus Jakarta Sans", "Segoe UI Variable", "Segoe UI", "system-ui", "-apple-system", "Roboto", "Helvetica Neue", "Arial", "sans-serif"];

    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#006EB6",     // the app's blue
            PrimaryDarken = "#00568F",
            Secondary = "#EC4899",   // pink, used for meetings (e.g. the New meeting button: Color.Secondary)
            SecondaryContrastText = "#FFFFFF",
            Tertiary = "#7C3AED",    // purple, used for repeating shifts
            Success = "#16A34A",
            Warning = "#F59E0B",
            Background = "#F3F6FB",  // a hint of blue, so white cards pop
            Surface = "#FFFFFF",
            AppbarBackground = Navy,
            TextPrimary = "#0E1B33",
            TextSecondary = "#5A6B85",
            LinesDefault = "#E3E8F1",
            ActionDefault = "#5A6B85",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = Font, LetterSpacing = "normal" },
            H4 = new H4Typography { FontFamily = Font, FontWeight = "800", LetterSpacing = "-0.025em" },
            H5 = new H5Typography { FontFamily = Font, FontWeight = "800", LetterSpacing = "-0.02em" },
            H6 = new H6Typography { FontFamily = Font, FontWeight = "700", LetterSpacing = "-0.01em" },
            Subtitle2 = new Subtitle2Typography { FontFamily = Font, FontWeight = "700" },
            // Normal-case buttons ("Add hours", not "ADD HOURS"), nice and bold
            Button = new ButtonTypography { FontFamily = Font, TextTransform = "none", FontWeight = "700", LetterSpacing = "normal" }
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "12px"
        }
    };
}
