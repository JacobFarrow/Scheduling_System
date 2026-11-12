using System;
using Byui.Schedule.Core.Common;
using TimeZoneConverter;

namespace Byui.Schedule.Infrastructure.Common
{
    public class Clock : IClock
    {
        private TimeZoneInfo _rexburgTimeZone;
        private TimeZoneInfo RexburgTimeZone
        {
            get
            {
                if (_rexburgTimeZone == null)
                {
                    // using the TZConvert Nuget since DotNet Core doesn't have a cross-platform way of doing this; using the Windows names with TZConvert will 
                    // even work on systems that use IANA names
                    _rexburgTimeZone = TZConvert.GetTimeZoneInfo("Mountain Standard Time");
                }

                return _rexburgTimeZone;
            }
        }

        public DateTimeOffset RexburgNow => TimeZoneInfo.ConvertTime(DateTimeOffset.Now, RexburgTimeZone);

        public DateTime RexburgDate => RexburgNow.Date;
    }
}