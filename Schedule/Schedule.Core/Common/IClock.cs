using System;

namespace Schedule.Core.Common
{
    /// <summary>
    /// The current date and time in the team's local time zone (set with "TimeZone" in appsettings.json).
    /// </summary>
    public interface IClock
    {
        DateTimeOffset Now { get; }
        DateTime Today { get; }
    }
}
