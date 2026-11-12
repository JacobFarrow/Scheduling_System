using Byui.Schedule.BlazorWebApp.Services;
using Microsoft.AspNetCore.Components;

namespace Byui.Schedule.BlazorWebApp.Components.Layout.Template;

public partial class TemplateChatBotComponent : ComponentBase
{
    [Inject] private HeaderFooterService HeaderFooterService { get; set; } = default!;
    [Inject] private IWebHostEnvironment Env { get; set; } = default!;

    private string _chatbotContent = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        _chatbotContent = Env.IsProduction()
            ? await HeaderFooterService.GetChatBotContentAsync() ?? ""
            : "<!-- chatbot content is not loaded in staging environment -->";
    }
}