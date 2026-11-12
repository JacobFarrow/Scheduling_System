# Schedule API Client(s)

## Description

TODO Describe what your API does.  What kind of data is returned? What actions does it allow to be taken?

## Setup & Configuration

This API follows the common configuration and setup of other BYU-Idaho API Clients. You can rely on the default configuration
sections and values, implement the `IApiOptions` interface, or use the `Action<ApiOptions>` setup to explicitly configure the API client(s).
If you're using multiple BYU-Idaho API Clients, you might want to have some things in common (like your Azure Client Id) but then 
override other configuration values. You can do this by providing the shared configuration values "lower on the stack" and then
override them with `IApiOptions` or the setup `Action<ApiOptions>`. The order of applying configurations is: Default Configuration, 
`IApiOptions`, then the setup `Action<ApiOptions>`. (See below for an example of how to do this.)

> In order to use an API Client you must provide a valid Azure Client Id (that has access to the API) and an Environment. You can
optionally provide a timeout (in seconds). If none is provided, the default .NET HttpClient timeout will be used.

### Default Configuration

To leverage the default configuration:

1. Put the required configuration values (Environment and ClientId) in your `appsettings.{environment}.json` file, in the default
section name using the default key. You may optionally provide the timeout as well.

   > The default section name is `Azure` and the default key is `ClientId`

   > The default section name is `ByuiApis` and the default keys are `Environment` and `TimeoutSeconds`

   ```json
   {
     "ByuiApis": {
       "Environment": "Production|Staging",
       "TimeoutSeconds": 30
     },
     "Azure": {
       "ClientId": "your-client-id"
     }
   }
   ```

2. When configuring your Infrastructure services, add the following line:

   ```csharp
   services.AddScheduleApi(config);
   ```

### IApiOptions Configuration

To be able to configure through the `appsettings.{environment}.json` file without using default configuration:

1. Put the required configuration values `ApiEnvironment` and `AzureClientId` in your `appsettings.{environment}.json` file. You may 
optionally provide the `ApiTimeoutSeconds` as well.

   ```json
   {
     "ApiEnvironment": "Production|Staging",
     "ApiTimeoutSeconds": 10,
     "AzureClientId": "your-client-id"
   }
   ```

2. Implement the `IApiOptions` on your `Settings.cs` file that the template automatically created and binds using the `IConfiguration`. 
If you put them in a different section in your settings file, you'll need to do a second `config.Bind("SectionName")` call.

   ```csharp
   services.AddScheduleApi(config);
   ```

3. When configuring your Infrastructure services, add the following line:

   ```csharp
   services.AddScheduleApi(config);
   ```

### Action<ApiOptions> Configuration

To be able to manually configure the API client(s) without using default configuration or `IApiOptions`:

1. When configuring your Infrastructure services, explicitly set the values of the `ApiOptions` object.
   ```csharp
   services.AddScheduleApi(config, options => {
      options.ApiEnvironment = ApiEnvironment.Staging;
      options.TimeoutSeconds = 10;
      options.AzureClientId = "your-client-id";
   });
   ```

### Example of combining configuration options

If I wanted to provide the ClientId through default configuration but did not want to use the `ByuiApis` configuration section and wanted
to have all APIs use the same timeout but one particular API use a longer timeout, I would:

1. Put the required configuration value (ClientId) in the `appsettings.{environment}.json` file.
   ```json
   {
     "Azure": {
       "ClientId": "your-client-id",
     }
   }
   ```

2. Put the `IApiOptions` values that I want to provide in a non-default way in the `appsettings.{environment}.json` file.
   ```json
   {
     "ApiEnvironment": "Production|Staging",
     "ApiTimeoutSeconds": 10
   }
   ```

3. Implement the `IApiOptions` interface on the `Settings.cs` file that the template automatically has created and will bind to your `IConfiguration`.
   ```csharp
   public class Settings : IApiOptions 
   {
      public ApiEnvironment? ApiEnvironment { get; set; }
      public string AzureClientId { get; set; }
      public int? ApiTimeoutSeconds { get; set; }
   }
   ```

4. When configuring your Infrastructure services, you'd have something like the following:
    ```csharp
    // this will use the default configuration and the provided IApiOptions
    services.AddScheduleApi(config);
    // this will use the default configuration, IApiOptions, and the provided Action<ApiOptions>
    services.AddSomeOtherByuiAPi(config, options => options.TimeoutSeconds = 60); 
    ```

> For this example:
> - The Client Id from the `Azure:ClientId` entry in the settings file will be used for both APIs
> - The Environment from the `ApiEnvironment` entry in the settings file will be used for both APIs
> - The `ApiTimeoutSeconds` entry in the settings file will be used for the Schedule API
> - The value configured in the `Action<ApiOptions>` (60) will be used for the SomeOtherByui API
