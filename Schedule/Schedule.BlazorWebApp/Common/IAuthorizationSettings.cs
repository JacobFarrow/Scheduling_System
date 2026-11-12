namespace Byui.Schedule.BlazorWebApp.Common;

public interface IAuthorizationSettings
{
    bool AllowAnonymous { get; }
    bool Impersonate { get; }
    User? ImpersonatedUser { get; }
}