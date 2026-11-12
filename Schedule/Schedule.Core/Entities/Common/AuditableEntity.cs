namespace Schedule.Core.Entities.Common
{
    /// <summary>
    /// Records who created and last changed a row. Filled in automatically when saving.
    /// </summary>
    public abstract class AuditableEntity : AuditableTimestampEntity
    {
        public string CreatedById { get; set; }
        public string CreatedByName { get; set; }

        public string LastUpdatedById { get; set; }
        public string LastUpdatedByName { get; set; }
    }
}
