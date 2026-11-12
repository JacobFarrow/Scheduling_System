namespace Byui.Schedule.Core.Entities
{
    /// <summary>
    /// "This employee is invited to this meeting." One row per person per meeting.
    /// </summary>
    public class MeetingAttendee
    {
        public int MeetingId { get; set; }
        public Meeting Meeting { get; set; }

        public int EmployeeId { get; set; }
        public Employee Employee { get; set; }
    }
}
