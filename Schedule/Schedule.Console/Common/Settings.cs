using System.ComponentModel.DataAnnotations;

namespace Byui.Schedule.Console.Common
{
    public class Settings
    {
        // Service Account
        //[Required] // TODO: Uncomment this line to enable validation of this property on application startup to avoid having missing properties when deploying to different environments.
        public string ServiceEnvironment { get; set; }

        //[Required] // TODO: Uncomment this line to enable validation of this property on application startup to avoid having missing properties when deploying to different environments.
        public string ServiceUsername { get; set; }

        //[Required] // TODO: Uncomment this line to enable validation of this property on application startup to avoid having missing properties when deploying to different environments.
        public string ServicePassword { get; set; }

        public string ServiceProtocol { get; set; }
        public string ServiceDomain { get; set; }
        public int? ServiceTimeout { get; set; }
        public string ServiceUrl { get; set; }

        // Database
        [Required(ErrorMessage = "No database connection string has been provided. If none is needed for this application, remove this property from the Settings.cs file.")]
        public string ConnectionString { get; set; }
    }
}