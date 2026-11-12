using System;
using Schedule.Core.Common;

namespace Schedule.Core.Test.Common
{
    public class UnitTestClock : IClock
    {
        private readonly DateTimeOffset _now;

        public DateTimeOffset Now => _now;
        public DateTime Today => _now.Date;

        public UnitTestClock() : this(DateTimeOffset.Now)
        {
        }

        public UnitTestClock(DateTimeOffset now)
        {
            _now = now;
        }
    }
}
