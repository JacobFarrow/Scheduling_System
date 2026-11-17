using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Schedule.Infrastructure.Identity;

namespace Schedule.BlazorWebApp.Services;

/// <summary>
/// Development only: fills an empty database with two sample groups, their people, hours and meetings
/// around the current week, so there's something to look at. Never runs on the real site.
/// <list type="bullet">
/// <item>Front Desk: Windy (supervisor), Alex, Priya, Sam</item>
/// <item>Library: Windy and Taylor (supervisors), Jamie, Morgan</item>
/// </list>
/// The sample accounts' password comes from "DevSeed:Password" in appsettings.Development.json
/// (or just use the quick "sign in as" buttons on the sign-in page).
/// </summary>
public class DevDataSeeder(
    AccountService accounts,
    GroupService groups,
    EmployeeService employees,
    IApplicationDbContextFactory dbFactory,
    IClock clock,
    IConfiguration config,
    ILogger<DevDataSeeder> logger)
{
    public async Task SeedAsync()
    {
        if (!config.GetValue("DevSeed:Enabled", defaultValue: true))
        {
            return; // e.g. the "first-run" launch profile, which starts empty on purpose
        }

        if (await accounts.AnyAccountsAsync())
        {
            return; // only fill a brand-new database
        }

        string? password = config["DevSeed:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("DevSeed:Password isn't set, so no sample data was created.");
            return;
        }

        (_, Group frontDesk) = await groups.CreateAsync("Front Desk");
        (_, Group library) = await groups.CreateAsync("Library");

        // Accounts (Windy supervises both groups)
        AppUser windy = await AccountAsync("Windy Weather", "windy@schedule.test", isBoss: true);
        AppUser taylor = await AccountAsync("Taylor Kim", "taylor@schedule.test", isBoss: true);
        AppUser alexUser = await AccountAsync("Alex Morgan", "alex@schedule.test", isBoss: false);
        AppUser priyaUser = await AccountAsync("Priya Patel", "priya@schedule.test", isBoss: false);
        AppUser samUser = await AccountAsync("Sam Rivera", "sam@schedule.test", isBoss: false);
        AppUser jamieUser = await AccountAsync("Jamie Fox", "jamie@schedule.test", isBoss: false);
        AppUser morganUser = await AccountAsync("Morgan Reed", "morgan@schedule.test", isBoss: false);

        async Task<AppUser> AccountAsync(string name, string email, bool isBoss) =>
            (await accounts.CreateAccountAsync(name, email, isBoss, password)).User!;

        // Group memberships
        Employee windyDesk = await employees.CreateAsync(frontDesk.Id, windy.Id, windy.DisplayName, isBoss: true);
        await employees.CreateAsync(library.Id, windy.Id, windy.DisplayName, isBoss: true);
        Employee taylorLib = await employees.CreateAsync(library.Id, taylor.Id, taylor.DisplayName, isBoss: true);
        Employee alex = await employees.CreateAsync(frontDesk.Id, alexUser.Id, alexUser.DisplayName, isBoss: false);
        Employee priya = await employees.CreateAsync(frontDesk.Id, priyaUser.Id, priyaUser.DisplayName, isBoss: false);
        Employee sam = await employees.CreateAsync(frontDesk.Id, samUser.Id, samUser.DisplayName, isBoss: false);
        Employee jamie = await employees.CreateAsync(library.Id, jamieUser.Id, jamieUser.DisplayName, isBoss: false);
        Employee morgan = await employees.CreateAsync(library.Id, morganUser.Id, morganUser.DisplayName, isBoss: false);

        await using IApplicationDbContext db = dbFactory.Create();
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

        // ----- Front Desk: three past weeks of varied hours, then this week -----
        for (int w = -3; w <= -1; w++)
        {
            Add(alex, w, DayOfWeek.Monday, 8, 0, 12, 0);
            Add(alex, w, DayOfWeek.Wednesday, 9 + (w + 3), 0, 17, 0);
            Add(priya, w, DayOfWeek.Tuesday, 9, 0, 17, 0);
            Add(priya, w, DayOfWeek.Thursday, 12, 0, 18 - (w + 3), 30);
            Add(sam, w, DayOfWeek.Friday, 8, 0, 12 + (w + 3), 0);
        }
        Add(alex, 0, DayOfWeek.Monday, 8, 0, 12, 0, repeats: true);
        Add(alex, 0, DayOfWeek.Wednesday, 13, 0, 17, 0);
        Add(alex, 0, DayOfWeek.Thursday, 9, 0, 15, 0);
        Add(priya, 0, DayOfWeek.Monday, 9, 0, 11, 30);
        Add(priya, 0, DayOfWeek.Wednesday, 8, 0, 16, 0);
        Add(priya, 0, DayOfWeek.Thursday, 12, 0, 18, 0);
        Add(sam, -1, DayOfWeek.Tuesday, 12, 0, 17, 0, repeats: true);
        Add(sam, 0, DayOfWeek.Monday, 10, 0, 14, 0);
        Add(sam, 0, DayOfWeek.Friday, 8, 0, 12, 0);

        // Supervisors keep hours too
        Add(windyDesk, -1, DayOfWeek.Tuesday, 8, 0, 12, 0, repeats: true);
        Add(windyDesk, 0, DayOfWeek.Thursday, 13, 0, 17, 0);

        // ----- Library -----
        Add(jamie, -1, DayOfWeek.Monday, 10, 0, 16, 0, repeats: true);
        Add(jamie, 0, DayOfWeek.Thursday, 12, 0, 18, 0);
        Add(morgan, 0, DayOfWeek.Tuesday, 9, 0, 13, 0);
        Add(morgan, 0, DayOfWeek.Wednesday, 9, 0, 13, 0);
        Add(morgan, -1, DayOfWeek.Friday, 13, 0, 17, 0);
        Add(taylorLib, 0, DayOfWeek.Wednesday, 12, 0, 16, 0);

        void Meet(Group group, string title, string location, MeetingType type, int week, DayOfWeek day, int startHour, int endHour, params Employee[] who) =>
            db.Meetings.Add(new Meeting
            {
                GroupId = group.Id,
                Title = title,
                Location = location,
                Type = type,
                Date = Day(week, day),
                StartTime = new TimeOnly(startHour, 0),
                EndTime = new TimeOnly(endHour, 0),
                Attendees = who.Select(e => new MeetingAttendee { EmployeeId = e.Id }).ToList()
            });

        Meet(frontDesk, "Staff meeting", "Room 214", MeetingType.Meeting, -1, DayOfWeek.Wednesday, 10, 11, alex, priya, sam);
        Meet(frontDesk, "Staff meeting", "Room 214", MeetingType.Meeting, 0, DayOfWeek.Wednesday, 10, 11, alex, priya, sam);
        Meet(frontDesk, "Training", "Room 101", MeetingType.Meeting, 0, DayOfWeek.Thursday, 13, 14, alex, sam);
        Meet(frontDesk, "Team lunch", "Break room", MeetingType.Event, -2, DayOfWeek.Friday, 12, 13, alex, priya, sam);
        Meet(library, "Shelving plan", "Library office", MeetingType.Meeting, 0, DayOfWeek.Tuesday, 11, 12, jamie, morgan);

        // Saved meeting locations (quick picks in the meeting pop-up)
        foreach (string place in new[] { "Room 214", "Room 101", "Break room", "Front desk" })
        {
            db.MeetingLocations.Add(new MeetingLocation { GroupId = frontDesk.Id, Name = place });
        }
        db.MeetingLocations.Add(new MeetingLocation { GroupId = library.Id, Name = "Library office" });

        await db.SaveChangesAsync();
        logger.LogInformation("Added sample groups, accounts, hours and meetings for development.");
    }
}
