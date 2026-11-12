namespace Byui.Schedule.Core.Entities.Common
{
    public abstract class AuditableEntity : AuditableTimestampEntity
    {
        public string CreatedByInumber { get; set; }
        public string CreatedByName { get; set; }

        public string LastUpdatedByInumber { get; set; }
        public string LastUpdatedByName { get; set; }
    }
}
