using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Byui.Schedule.BlazorWebApp.Common;

/// <summary>
/// Implemented to work with the blazor way of working with authentication state and the current user service.
/// </summary>
/// <remarks>
/// Documentation: <see href="https://learn.microsoft.com/en-us/aspnet/core/blazor/security/server/additional-scenarios?view=aspnetcore-8.0#circuit-handler-to-capture-users-for-custom-services"/>
/// </remarks>
internal sealed class UserCircuitHandler(
    AuthenticationStateProvider authenticationStateProvider,
    UserClaimsPrincipal userClaimsPrincipal) : CircuitHandler, IDisposable
{
    public override Task OnCircuitOpenedAsync(Circuit circuit,
        CancellationToken cancellationToken)
    {
        authenticationStateProvider.AuthenticationStateChanged +=
            AuthenticationChanged;

        return base.OnCircuitOpenedAsync(circuit, cancellationToken);
    }

    private void AuthenticationChanged(Task<AuthenticationState> task)
    {
        _ = UpdateAuthentication(task);

        async Task UpdateAuthentication(Task<AuthenticationState> task)
        {
            try
            {
#pragma warning disable VSTHRD003 // Avoid awaiting foreign Tasks
                AuthenticationState state = await task;
#pragma warning restore VSTHRD003 // Avoid awaiting foreign Tasks
                SetUserData(state.User);
            }
            catch
            {
            }
        }
    }

    public override async Task OnConnectionUpAsync(Circuit circuit,
        CancellationToken cancellationToken)
    {
        AuthenticationState state = await authenticationStateProvider.GetAuthenticationStateAsync();
        SetUserData(state.User);
    }

    public void Dispose()
    {
        authenticationStateProvider.AuthenticationStateChanged -= AuthenticationChanged;
    }

    private void SetUserData(ClaimsPrincipal user)
    {
        userClaimsPrincipal.ClaimsPrincipal = user;
    }
}
