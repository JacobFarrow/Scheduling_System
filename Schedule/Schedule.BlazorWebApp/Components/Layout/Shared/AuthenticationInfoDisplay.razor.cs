using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Shared;

public partial class AuthenticationInfoDisplay : ComponentBase
{
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private AuthenticationStateProvider AuthStateProvider { get; set; } = default!;
    [Inject] private ILogger<AuthenticationInfoDisplay> Logger { get; set; } = default!;

    public bool IsAuthenticated { get; private set; }
    public string IdentityName { get; private set; } = string.Empty;
    public IEnumerable<string> Roles { get; private set; } = [];
    public IEnumerable<Claim> Claims { get; private set; } = [];

    protected override async Task OnInitializedAsync()
    {
        await LoadAuthenticationStateAsync();
    }

    private async Task LoadAuthenticationStateAsync()
    {
        try
        {
            AuthenticationState authState = await AuthStateProvider.GetAuthenticationStateAsync();
            IsAuthenticated = authState.User.Identity?.IsAuthenticated ?? false;
            IdentityName = authState.User.Identity?.Name ?? string.Empty;

            Claims = authState.User.Claims;
            Roles = authState.User.Claims
                .Where(c => c.Type == ClaimTypes.Role || c.Type == "role")
                .Select(c => c.Value);

            //Logger.LogInformation("Authentication info loaded. Authenticated: {IsAuthenticated}, Identity: {IdentityName}, Roles: {Roles}",
                //IsAuthenticated, IdentityName, string.Join(", ", Roles));
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error loading authentication state");
        }
    }

    public async Task RefreshAsync()
    {
        await LoadAuthenticationStateAsync();
        StateHasChanged();
    }
}
