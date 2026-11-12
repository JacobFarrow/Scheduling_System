using System.Diagnostics;
using System.Text.RegularExpressions;
using Byui.Schedule.BlazorWebApp.Common;
using Microsoft.Extensions.Caching.Memory;

namespace Byui.Schedule.BlazorWebApp.Services;

/// <summary>
/// This service provides methods to retrieve and cache html content for the application.
/// </summary>
/// <param name="settings"></param>
/// <param name="memoryCache"></param>
/// <param name="env"></param>
/// <param name="httpClient"></param>
/// <param name="configuration"></param>
public partial class HeaderFooterService(
    IHeaderFooterSettings settings,
    IMemoryCache memoryCache,
    IWebHostEnvironment env,
    HttpClient httpClient)
{
    private readonly IHeaderFooterSettings _settings = settings;
    private readonly IMemoryCache _memoryCache = memoryCache;
    private readonly IWebHostEnvironment _env = env;
    private readonly HttpClient _httpClient = httpClient;
    private static readonly SemaphoreSlim _templateLoadSemaphore = new(1, 1);

    public async Task<string> GetHeadMetaContentAsync()
    {
        string content = await GetSegmentContentAsync("headMeta");

        // Only replace manifest in development due to CORS issues with localhost
        if (!string.IsNullOrEmpty(content) && !_env.IsProduction())
        {
            content = ReplaceWebManifestRegEx().Replace(content, "");
        }

        return content;
    }

    public async Task<string> GetHeadContentAsync() =>
        await GetSegmentContentAsync("headLinks");

    public async Task<string> GetHeaderContentAsync(bool constrainWidth)
    {
        string content = await GetSegmentContentAsync("headerLogo");
        if (!string.IsNullOrEmpty(content))
        {
            // Replace {byui-template-title} with the AppTitle from settings
            content = content.Replace("{{byui-template-title}}", _settings.AppTitle);
            // This allows us to remove the constraing width class from the header
            if (!constrainWidth)
            {
                // Just remove the class that is restraining the header width
                content = content.Replace("header-constrained", "");
            }
            return content;
        }
        return content;
    }

    public async Task<string> GetFooterContentAsync()
    {
        string content = await GetSegmentContentAsync("footer");
        // This allows us to always have the current year in the footer, even if the template is not updated
        content = ReplaceCopyrightYearRegEx().Replace(content ?? "", DateTime.Now.Year.ToString());

        return content;
    }

    // Get the Google Analytics or whatever we are currently using for tracking
    public async Task<string> GetTrackingContentAsync() =>
        await GetSegmentContentAsync("tracking");

    // Get the chatbot content (cutomer experience), if any
    public async Task<string> GetChatBotContentAsync() =>
        await GetSegmentContentAsync("chatbot");

    public string GetAppTitle() => _settings.AppTitle;


    /// <summary>
    /// Used to retrieve a specific segment of the HTML template. Uses the cache if available.
    /// </summary>
    /// <param name="segmentName"></param>
    /// <returns></returns>
    private async Task<string> GetSegmentContentAsync(string segmentName)
    {
        if (string.IsNullOrEmpty(_settings.HtmlTemplateFileLocation) || string.IsNullOrEmpty(segmentName))
        {
            return string.Empty;
        }

        string cacheKey = $"HeaderFooter:Segment:{segmentName}";
        if (_memoryCache.TryGetValue(cacheKey, out string? content))
        {
            return content ?? string.Empty;
        }

        try
        {
            string templateContent = await GetTemplateContentAsync();
            if (string.IsNullOrEmpty(templateContent))
            {
                return string.Empty;
            }

            content = ExtractSegment(templateContent, segmentName);

            // Cache until midnight
            var expiration = new DateTimeOffset(DateTime.Today.AddDays(1));
            _memoryCache.Set(cacheKey, content, expiration);

            return content;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Read the HTML template file and cache its content.
    /// Use SemaphoreSlim to ensure only one thread loads the template at a time.
    /// </summary>
    /// <returns></returns>
    private async Task<string> GetTemplateContentAsync()
    {
        string cacheKey = $"HeaderFooter:Html";

        // First check cache without locking
        if (_memoryCache.TryGetValue(cacheKey, out string? cachedContent))
        {
            return cachedContent ?? string.Empty;
        }

        // Use semaphore to ensure only one thread loads the template
        await _templateLoadSemaphore.WaitAsync();
        try
        {
            // Double-check cache after acquiring lock
            if (_memoryCache.TryGetValue(cacheKey, out cachedContent))
            {
                return cachedContent ?? string.Empty;
            }

            bool runningAsProductionInDevelopment = _env.IsProduction() && Debugger.IsAttached;

            string fileLocation = _settings.HtmlTemplateFileLocation;
            if (runningAsProductionInDevelopment)
            { 
                fileLocation = fileLocation.Replace("http://localhost", "https://web.byui.edu");
            }

                if (fileLocation.StartsWith('~') || fileLocation.StartsWith('/'))
            {
                string webRoot = _env.ContentRootPath;
                fileLocation = Path.Combine(webRoot, fileLocation.TrimStart('~', '/'));
            }

            var uri = new Uri(fileLocation, UriKind.RelativeOrAbsolute);
            string content = uri.IsFile && File.Exists(fileLocation)
                ? await File.ReadAllTextAsync(fileLocation)
                : await _httpClient.GetStringAsync(uri);

            if (runningAsProductionInDevelopment)
            {
                content = content.Replace("\"/", "\"https://web.byui.edu/");
            }

            // Cache until midnight
            var expiration = new DateTimeOffset(DateTime.Today.AddDays(1));
            _memoryCache.Set(cacheKey, content, expiration);


            return content;
        }
        catch (Exception)
        {
            return string.Empty;
        }
        finally
        {
            _templateLoadSemaphore.Release();
        }
    }

    /// <summary>
    /// Extracts a specific segment from the HTML template content.
    /// </summary>
    /// <param name="templateContent"></param>
    /// <param name="segmentName"></param>
    /// <returns></returns>
    private static string ExtractSegment(string templateContent, string segmentName)
    {
        string beginMarker = $"<!-- BEGIN:{segmentName} -->";
        string endMarker = $"<!-- END:{segmentName} -->";

        int beginIndex = templateContent.IndexOf(beginMarker, StringComparison.OrdinalIgnoreCase);
        if (beginIndex == -1)
        {
            return string.Empty;
        }

        int contentStartIndex = beginIndex + beginMarker.Length;
        int endIndex = templateContent.IndexOf(endMarker, contentStartIndex, StringComparison.OrdinalIgnoreCase);
        return endIndex == -1
            ? string.Empty
            : templateContent[contentStartIndex..endIndex].Trim();
    }

    // Faster due to compiled regex
    // Looking for <link rel="manifest" href="manifest.webmanifest"> in the head meta content
    [GeneratedRegex("<link[^>]*rel=[\"']manifest[\"'][^>]*>", RegexOptions.IgnoreCase, "en-US")]
    private static partial Regex ReplaceWebManifestRegEx();

    // Replace the copyright year in the footer content with the current year
    [GeneratedRegex("(?<=<span\\s+id=[\"']copyright-year[\"']\\s*>)\\d{4}(?=</span>)", RegexOptions.IgnoreCase, "en-US")]
    private static partial Regex ReplaceCopyrightYearRegEx();
}