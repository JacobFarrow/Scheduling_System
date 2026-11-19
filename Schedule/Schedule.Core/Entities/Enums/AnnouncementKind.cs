namespace Schedule.Core.Entities.Enums
{
    public enum AnnouncementKind
    {
        /// <summary>Something to know or remember (blue).</summary>
        Info = 1,

        /// <summary>A special event coming up (pink).</summary>
        Event = 2,

        /// <summary>A warning, like a closure or change of hours (amber).</summary>
        Important = 3
    }
}
