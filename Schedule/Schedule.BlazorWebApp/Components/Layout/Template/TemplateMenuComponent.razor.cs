using Byui.Schedule.BlazorWebApp.Common.Menu;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Template;

public partial class TemplateMenuComponent : ComponentBase, IDisposable
{
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private MenuState MenuState { get; set; } = default!;

    [Parameter]
    public bool ConstrainWidth { get; set; } = false;

    protected override void OnInitialized()
    {
        MenuState.OnChange += HandleMenuStateChange;
        NavigationManager.LocationChanged += OnLocationChanged;
        UpdateActiveMenuItems();
    }

    private async void HandleMenuStateChange()
    {
        await InvokeAsync(() =>
        {
            UpdateActiveMenuItems();
            StateHasChanged();
            _ = ReinitializeMenuJavaScript();
        });
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await ReinitializeMenuJavaScript();
        }
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        // When navigation occurs, update active menu items
        UpdateActiveMenuItems();

        // Force a re-render
        StateHasChanged();
    }

    private void UpdateActiveMenuItems()
    {
        // Don't process if menu items haven't been set yet
        if (MenuState.MenuItems == null || MenuState.MenuItems.Count == 0)
        {
            return;
        }

        ResetActiveStates(MenuState.MenuItems);
        string currentPath = NavigationManager.ToBaseRelativePath(NavigationManager.Uri);
        currentPath = string.IsNullOrEmpty(currentPath) ? "/" : "/" + currentPath;
        SetActiveByPath(MenuState.MenuItems, currentPath);
    }

    // Recursively reset active states for all menu items
    private static void ResetActiveStates(List<MenuItem> items)
    {
        foreach (MenuItem item in items)
        {
            item.IsActive = false;

            if (item.Children != null && item.Children.Count > 0)
            {
                ResetActiveStates(item.Children);
            }
        }
    }

    // Recursively set active states for menu items based on current path
    // Returns true if an active menu item was found in this branch
    private static bool SetActiveByPath(List<MenuItem> items, string currentPath)
    {
        bool isChildActive = false;

        foreach (MenuItem item in items)
        {
            // Check if this item's URL matches the current path
            if (!string.IsNullOrEmpty(item.Url))
            {
                string itemUrl = item.Url;
                if (!itemUrl.StartsWith('/'))
                {
                    itemUrl = "/" + itemUrl;
                }

                // Check for exact match or if item URL is homepage and current path is also homepage
                if (currentPath.Equals(itemUrl, StringComparison.OrdinalIgnoreCase) ||
                   (itemUrl == "/" && currentPath == "/"))
                {
                    item.IsActive = true;
                    return true;
                }
            }

            // Check child items (if any)
            if (item.Children != null && item.Children.Count > 0)
            {
                if (SetActiveByPath(item.Children, currentPath))
                {
                    // Set parent as active if child is active
                    item.IsActive = true;
                    isChildActive = true;
                }
            }
        }

        return isChildActive;
    }

    // Clean up event handler on component disposal
    public void Dispose()
    {
        MenuState.OnChange -= HandleMenuStateChange;
        NavigationManager.LocationChanged -= OnLocationChanged;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Build out each menu item recursively with authorization checks.
    /// </summary>
    private RenderFragment RenderMenuItem(MenuItem item) => builder =>
    {
        // If item requires a policy, wrap it in AuthorizeView
        if (!string.IsNullOrEmpty(item.RequiredPolicy))
        {
            builder.OpenComponent<AuthorizeView>(0);
            builder.AddAttribute(1, "Policy", item.RequiredPolicy);
            builder.AddAttribute(2, "Authorized", (RenderFragment<AuthenticationState>)(context =>
            {
                return (RenderFragment)(childBuilder => RenderMenuItemContent(item, childBuilder));
            }));
            builder.CloseComponent();
        }
        else
        {
            // No policy required, render directly
            RenderMenuItemContent(item, builder);
        }
    };

    private void RenderMenuItemContent(MenuItem item, RenderTreeBuilder builder)
    {
        if (item.Children != null && item.Children.Count > 0)
        {
            builder.OpenElement(0, "li");
            builder.AddAttribute(1, "class", $"byui-template-submenu{(item.IsActive ? " byui-template-active-parent byui-template-accordion-item" : " byui-template-accordion-item")}");
            builder.OpenElement(2, "div");
            builder.AddContent(3, item.Title);
            builder.AddMarkupContent(4, @"<span class=""byui-template-accordion-indicator""><svg viewBox=""0 0 960 960"" fill=""currentColor""><path d=""M480-345 240-585l56-56 184 184 184-184 56 56-240 240Z""></path></svg></span>");
            builder.CloseElement();
            builder.OpenElement(5, "div");
            builder.AddAttribute(6, "class", "position-relative");
            builder.OpenElement(7, "ul");
            builder.AddAttribute(8, "class", "byui-template-submenu-item byui-template-accordion-content");
            foreach (MenuItem child in item.Children)
            {
                builder.AddContent(9, RenderMenuItem(child));
            }
            builder.CloseElement(); // ul
            builder.CloseElement(); // div
            builder.CloseElement(); // li
        }
        else
        {
            builder.OpenElement(10, "li");
            if (item.IsActive)
            {
                builder.AddAttribute(11, "class", "byui-template-active");
            }
            builder.OpenElement(12, "a");
            builder.AddAttribute(13, "href", NavigationManager.ToAbsoluteUri(item.Url).AbsoluteUri);
            builder.AddAttribute(14, "title", item.Title);
            if (item.IsActive)
            {
                builder.AddAttribute(15, "class", "byui-template-active");
            }
            if (item.LoadEntirePage)
            {
                builder.AddAttribute(16, "data-enhance-nav", "false");
            }
            builder.AddContent(17, item.Title);
            builder.CloseElement(); // a
            builder.CloseElement(); // li
        }
    }

    private async Task ReinitializeMenuJavaScript()
    {
        try
        {
            // Small delay to ensure DOM is updated
            await Task.Delay(50);

            // Call the Blazor-aware reinitialization method (this will close the menu)
            await JSRuntime.InvokeVoidAsync("byuiTemplate.reinitializeForBlazor");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error reinitializing menu JavaScript: {ex.Message}");
        }
    }
}