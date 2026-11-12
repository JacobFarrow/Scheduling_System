namespace Byui.Schedule.BlazorWebApp.Common;

/// <summary>
/// How a person is shown everywhere in the app: their colour, initials and first name.
/// </summary>
public static class PersonStyle
{
    // One colour per person, picked by their Id so it stays the same every week and on every page
    private static readonly string[] Colors =
    [
        "#0EA5E9", "#8B5CF6", "#10B981", "#F43F5E", "#D946EF",
        "#6366F1", "#14B8A6", "#EC4899", "#84CC16", "#EF4444"
    ];

    public static string ColorFor(int employeeId) => Colors[Math.Abs(employeeId) % Colors.Length];

    public static string Initials(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));

    public static string FirstName(string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}
