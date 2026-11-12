using System;

namespace Byui.Schedule.Core.Entities.Common
{
    public abstract class AuditableTimestampEntity
    {
        public DateTimeOffset CreatedOn { get; set; }

        public DateTimeOffset? LastUpdatedOn { get; set; }
    }
}
