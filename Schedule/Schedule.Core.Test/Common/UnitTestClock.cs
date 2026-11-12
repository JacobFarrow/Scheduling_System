using System;
using Byui.Schedule.Core.Common;

namespace Byui.Schedule.Core.Test.Common
{
    public class UnitTestClock : IClock
    {
        private readonly DateTimeOffset _specificRexburgTimestamp;

        public DateTimeOffset RexburgNow => _specificRexburgTimestamp;
        public DateTime RexburgDate => _specificRexburgTimestamp.Date;

        public UnitTestClock()
        {
            _specificRexburgTimestamp = DateTimeOffset.Now;
        }

        public UnitTestClock(DateTimeOffset specificRexburgTimestamp)
        {
            _specificRexburgTimestamp = specificRexburgTimestamp;
        }
    }
}
