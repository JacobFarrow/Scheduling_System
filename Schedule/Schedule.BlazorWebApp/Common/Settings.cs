using System.ComponentModel.DataAnnotations;

namespace Byui.Schedule.BlazorWebApp.Common;

public class Settings : IHeaderFooterSettings, IAuthorizationSettings
{
    // Head, meta, tracking, menu, chatbot, footer
    [Required] public string HtmlTemplateFileLocation { get; set; } = "Undefined";

    [Required] public string AppTitle { get; set; } = "Undefined";

    // authentication/authorization
    public bool AllowAnonymous { get; set; }
    public bool Impersonate { get; set; }
    public User? ImpersonatedUser { get; set; }
    public List<User>? ImpersonatedUsers { get; set; }

    //All SOA Services
    //[Required] // TODO: Uncomment this line to enable validation of this property on application startup to avoid having missing properties when deploying to different environments.
    public string? ServiceEnvironment { get; set; }

    //[Required] // TODO: Uncomment this line to enable validation of this property on application startup to avoid having missing properties when deploying to different environments.
    public string? ServiceUsername { get; set; }

    //[Required] // TODO: Uncomment this line to enable validation of this property on application startup to avoid having missing properties when deploying to different environments.
    public string? ServicePassword { get; set; }

    public string? ServiceProtocol { get; set; }
    public string? ServiceDomain { get; set; }
    public int? ServiceTimeout { get; set; }
    public string? ServiceUrl { get; set; }

    // Core Settings
    public int ChunkSize { get; set; }
    public int ThreadCount { get; set; }

    // Database
    //[Required(ErrorMessage = "No database connection string has been provided. If none is needed for this application, remove this property from the Settings.cs file.")]
    //public string ConnectionString { get; set; }
}