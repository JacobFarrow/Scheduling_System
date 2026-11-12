using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;

namespace Schedule.BlazorWebApp.Services;

/// <summary>
/// Development only: fills an empty database with sample accounts, hours and meetings around the current
/// week, so there's something to look at. Never runs on the real site.
/// The sample accounts' password comes from "DevSeed:Password" in appsettings.Development.json
/// (or just use the quick "sign in as" buttons on the sign-in page).
/// </summary>
public class DevDataSeeder(
    AccountService accounts,
    EmployeeService employees,
    IApplicationDbContext db,
    IClock clock,
    IConfiguration config,
    ILogger<DevDataSeeder> logger)
{
    public async Task SeedAsync()
    {
        if (await accounts.AnyAccountsAsync())
        {
            return; // only fill a brand-new database
        }

        string? password = config["DevSeed:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("DevSeed:Password isn't set, so no sample accounts were created.");
            return;
        }

        await accounts.CreatePersonAsync("Windy Weather", "windy@schedule.test", isBoss: true, password);
        await accounts.CreatePersonAsync("Alex Morgan", "alex@schedule.test", isBoss: false, password);
        await accounts.CreatePersonAsync("Priya Patel", "priya@schedule.test", isBoss: false, password);
        await accounts.CreatePersonAsync("Sam Rivera", "sam@schedule.test", isBoss: false, password);

        List<Employee> team = await employees.GetTeamAsync();
        Employee alex = team.Single(e => e.Name == "Alex Morgan");
        Employee priya = team.Single(e => e.Name == "Priya Patel");
        Employee sam = team.Single(e => e.Name == "Sam Rivera");

        DateOnly thisWeek = ScheduleService.WeekStartOf(DateOnly.FromDateTime(clock.Today));
        DateOnly Day(int week, DayOfWeek day) => thisWeek.AddDays(7 * week + ((int)day + 6) % 7);

        void Add(Employee e, int week, DayOfWeek day, int startHour, int startMin, int endHour, int endMin, bool repeats = false) =>
            db.Shifts.Add(new Shift
            {
                EmployeeId = e.Id,
                Date = Day(week, day),
                StartTime = new TimeOnly(startHour, startMin),
                EndTime = new TimeOnly(endHour, endMin),
                IsRecurring = repeats
            });

        // Three past weeks of varied hours
        for (int w = -3; w <= -1; w++)
        {
            Add(alex, w, DayOfWeek.Monday, 8, 0, 12, 0);
            Add(alex, w, DayOfWeek.Wednesday, 9 + (w + 3), 0, 17, 0);
            Add(priya, w, DayOfWeek.Tuesday, 9, 0, 17, 0);
            Add(priya, w, DayOfWeek.Thursday, 12, 0, 18 - (w + 3), 30);
            Add(sam, w, DayOfWeek.Friday, 8, 0, 12 + (w + 3), 0);
        }

        // This week (and repeating from here on)
        Add(alex, 0, DayOfWeek.Monday, 8, 0, 12, 0, repeats: true);
        Add(alex, 0, DayOfWeek.Wednesday, 13, 0, 17, 0);
        Add(alex, 0, DayOfWeek.Thursday, 9, 0, 15, 0);
        Add(priya, 0, DayOfWeek.Monday, 9, 0, 11, 30);
        Add(priya, 0, DayOfWeek.Wednesday, 8, 0, 16, 0);
        Add(priya, 0, DayOfWeek.Thursday, 12, 0, 18, 0);
        Add(sam, -1, DayOfWeek.Tuesday, 12, 0, 17, 0, repeats: true);
        Add(sam, 0, DayOfWeek.Monday, 10, 0, 14, 0);
        Add(sam, 0, DayOfWeek.Friday, 8, 0, 12, 0);

        void Meet(string title, string location, MeetingType type, int week, DayOfWeek day, int startHour, int endHour, params Employee[] who) =>
            db.Meetings.Add(new Meeting
            {
                Title = title,
                Location = location,
                Type = type,
                Date = Day(week, day),
                StartTime = new TimeOnly(startHour, 0),
                EndTime = new TimeOnly(endHour, 0),
                Attendees = who.Select(e => new MeetingAttendee { EmployeeId = e.Id }).ToList()
            });

        Meet("Staff meeting", "Room 214", MeetingType.Meeting, -1, DayOfWeek.Wednesday, 10, 11, alex, priya, sam);
        Meet("Staff meeting", "Room 214", MeetingType.Meeting, 0, DayOfWeek.Wednesday, 10, 11, alex, priya, sam);
        Meet("Training", "Room 101", MeetingType.Meeting, 0, DayOfWeek.Thursday, 13, 14, alex, sam);
        Meet("Team lunch", "Break room", MeetingType.Event, -2, DayOfWeek.Friday, 12, 13, alex, priya, sam);

        await db.SaveChangesAsync();
        logger.LogInformation("Added sample accounts, hours and meetings for development.");
    }
}
