using Byui.Schedule.BlazorWebApp.Common;

namespace Byui.Schedule.BlazorWebApp.Services;

public class ApplicationService(Settings settings)
{
    private readonly Settings _settings = settings;

    public string GetTitle()
    {
        return _settings.AppTitle;
    }
}