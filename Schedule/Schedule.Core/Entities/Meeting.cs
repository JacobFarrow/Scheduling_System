using System;
using System.Collections.Generic;
using Schedule.Core.Entities.Common;
using Schedule.Core.Entities.Enums;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A meeting or event a boss adds. Shows on the schedules of the people in <see cref="Attendees"/>.
    /// </summary>
    public class Meeting : AuditableEntity
    {
        public int Id { get; set; }

        /// <summary>The group the meeting belongs to.</summary>
        public int GroupId { get; set; }
        public Group Group { get; set; }

        public string Title { get; set; }
        public string Description { get; set; }
        public string Location { get; set; }
        public MeetingType Type { get; set; } = MeetingType.Meeting;

        public DateOnly Date { get; set; }
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }

        public List<MeetingAttendee> Attendees { get; set; } = new();
    }
}
