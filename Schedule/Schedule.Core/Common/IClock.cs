using System;

namespace Byui.Schedule.Core.Common
{
    public interface IClock
    {
        DateTimeOffset RexburgNow { get; }
        DateTime RexburgDate { get; }
    }
}