using Microsoft.AspNetCore.Components;
using Schedule.Core.Entities;

namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// How a person is shown everywhere in the app: their colour, photo, initials and first name.
/// </summary>
public static class PersonStyle
{
    /// <summary>
    /// The colours people can pick on their profile. Someone who hasn't picked one gets one of these
    /// by their Id, so it stays the same every week and on every page.
    /// All are dark enough for white text on top.
    /// </summary>
    public static readonly IReadOnlyList<string> Palette =
    [
        "#0EA5E9", "#2563EB", "#6366F1", "#8B5CF6", "#D946EF", "#EC4899",
        "#F43F5E", "#EF4444", "#EA580C", "#84CC16", "#10B981", "#14B8A6"
    ];

    /// <summary>The colour someone picked, or their automatic one.</summary>
    public static string ColorFor(Employee person) =>
        IsValidColor(person.Color) ? person.Color : AutoColorFor(person.Id);

    // The order automatic colours are handed out in: each one far from the one before (blue, orange, purple,
    // green, pink, ...) so people added one after another are easy to tell apart on the calendars and charts
    private static readonly int[] AutoOrder = [0, 8, 3, 10, 5, 1, 9, 6, 2, 11, 4, 7];

    /// <summary>The colour someone gets when they haven't picked one.</summary>
    public static string AutoColorFor(int employeeId) => Palette[AutoOrder[Math.Abs(employeeId) % AutoOrder.Length]];

    /// <summary>Only colours from the palette are allowed (they're written into the page's styles).</summary>
    public static bool IsValidColor(string? color) =>
        color != null && Palette.Contains(color, StringComparer.OrdinalIgnoreCase);

    /// <summary>The address of someone's profile photo, or null if they don't have one.</summary>
    public static string? PhotoUrl(Employee person) =>
        person.PhotoVersion == null ? null : $"photos/{person.Id}?v={Uri.EscapeDataString(person.PhotoVersion)}";

    /// <summary>
    /// What goes inside a round avatar: their photo if they have one, otherwise their initials.
    /// Put it inside the existing avatar span (which sets the size and colour).
    /// </summary>
    public static RenderFragment Avatar(Employee person) => builder =>
    {
        string? photo = PhotoUrl(person);
        if (photo != null)
        {
            builder.OpenElement(0, "img");
            builder.AddAttribute(1, "class", "avatar-photo");
            builder.AddAttribute(2, "src", photo);
            builder.AddAttribute(3, "alt", "");
            builder.AddAttribute(4, "loading", "lazy");
            builder.CloseElement();
        }
        else
        {
            builder.AddContent(5, Initials(person.Name));
        }
    };

    public static string Initials(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));

    public static string FirstName(string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}
