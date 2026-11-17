namespace Schedule.Core.Entities
{
    /// <summary>
    /// A place a group often meets (like "Room 214"). Offered as a quick pick in the meeting pop-up;
    /// people can still type any other location.
    /// </summary>
    public class MeetingLocation
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        public string Name { get; set; }
    }
}
