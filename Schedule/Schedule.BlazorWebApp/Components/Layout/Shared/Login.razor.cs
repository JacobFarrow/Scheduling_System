using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Shared
{
    public partial class Login
    {
        [Inject] protected NavigationManager NavigationManager { get; set; } = null!;
        [Inject] protected ILogger<Login> Logger { get; set; } = null!;

        [SupplyParameterFromQuery] public string ReturnUrl { get; set; } = string.Empty;

        protected override void OnInitialized()
        {
            // Get the current URL as the return URL if none is provided
            string currentUrl = NavigationManager.Uri;
            string currentPath = NavigationManager.ToBaseRelativePath(currentUrl);
            // Get the base path (e.g., "/deploydir/")
            string basePath = new Uri(NavigationManager.BaseUri).AbsolutePath.TrimEnd('/');

            // Combine base path and current path to get the correct return URL
            string combinedPath = $"/{basePath}/{currentPath}".Replace("//", "/");

            // If no return URL is provided, use the combined path
            string actualReturnUrl = !string.IsNullOrEmpty(ReturnUrl) ? ReturnUrl : combinedPath;

            Logger.LogInformation("Login component loaded. Current Path: {CurrentPath}, Base Path: {BasePath}, Return URL: {ReturnUrl}, Actual Return URL: {ActualReturnUrl}", currentPath, basePath, ReturnUrl ?? "null", actualReturnUrl);

            // Redirect to the auth controller endpoint with the proper return URL
            string loginUrl = $"auth/login?returnUrl={Uri.EscapeDataString(actualReturnUrl)}";

            Logger.LogInformation("Redirecting to login endpoint: {LoginUrl}", loginUrl);
            NavigationManager.NavigateTo(loginUrl, forceLoad: true);
        }
    }
}