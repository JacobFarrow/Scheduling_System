using System;
using Schedule.Core.Common;
using Microsoft.Extensions.Configuration;
using TimeZoneConverter;

namespace Schedule.Infrastructure.Common
{
    /// <summary>
    /// The current time in the team's time zone. Set "TimeZone" in appsettings.json
    /// (Windows or IANA name, e.g. "Mountain Standard Time" or "America/Denver"). Defaults to Mountain time.
    /// </summary>
    public class Clock : IClock
    {
        private readonly TimeZoneInfo _timeZone;

        public Clock(IConfiguration configuration)
        {
            string name = configuration["TimeZone"];
            // TZConvert understands both Windows and IANA names on every operating system
            _timeZone = TZConvert.GetTimeZoneInfo(string.IsNullOrWhiteSpace(name) ? "Mountain Standard Time" : name);
        }

        public DateTimeOffset Now => TimeZoneInfo.ConvertTime(DateTimeOffset.Now, _timeZone);

        public DateTime Today => Now.Date;
    }
}
