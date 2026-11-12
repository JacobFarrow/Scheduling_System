namespace Byui.Schedule.BlazorWebApp.Common;

public interface IAuthorizationSettings
{
    bool AllowAnonymous { get; }
    bool Impersonate { get; }
    User? ImpersonatedUser { get; }

    /// <summary>Development only: extra pretend users you can switch between (e.g. a boss and a coworker).</summary>
    List<User>? ImpersonatedUsers { get; }
}