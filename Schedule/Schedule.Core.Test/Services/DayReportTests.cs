using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Day reports: what someone did on a day they worked, and whether it came in.</summary>
    public class DayReportTests : IDisposable
    {
        private static readonly DateOnly Today = new(2026, 11, 20); // a Friday
        private static readonly DateTimeOffset FivePmToday = new(2026, 11, 20, 17, 0, 0, TimeSpan.FromHours(-7));

        private readonly TestDatabase _test = new();
        private readonly DayReportService _dayReports;
        private readonly ScheduleService _schedule;
        private readonly ReportService _reports;

        public DayReportTests()
        {
            _dayReports = new DayReportService(_test.Factory);
            _schedule = new ScheduleService(_test.Factory);
            _reports = new ReportService(new EmployeeService(_test.Factory), _schedule, new MeetingService(_test.Factory),
                _dayReports, new UnitTestClock(FivePmToday));
        }

        public void Dispose() => _test.Dispose();

        private static TimeOnly T(int hour) => new(hour, 0);

        [Fact]
        public async Task Sending_a_report_saves_it_with_the_time()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");

            Result result = await _dayReports.SaveAsync(alex.Id, Today, "Answered emails\nFiled the invoices", FivePmToday);

            Assert.True(result.Success);
            DayReport saved = await _dayReports.GetAsync(alex.Id, Today);
            Assert.Equal("Answered emails\nFiled the invoices", saved.Text);
            Assert.Equal(FivePmToday, saved.SubmittedOn);
        }

        [Fact]
        public async Task Changing_it_later_keeps_when_it_was_first_sent()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _dayReports.SaveAsync(alex.Id, Today, "First go", FivePmToday);

            await _dayReports.SaveAsync(alex.Id, Today, "First go\nAnd one more thing", FivePmToday.AddDays(2));

            DayReport saved = await _dayReports.GetAsync(alex.Id, Today);
            Assert.Equal("First go\nAnd one more thing", saved.Text);
            Assert.Equal(FivePmToday, saved.SubmittedOn);
            Assert.Single(await _test.Db.DayReports.ToListAsync());
        }

        [Theory]
        [InlineData("   ", 0)]      // nothing written
        [InlineData("Planning", 1)] // a day that hasn't happened yet
        public async Task Bad_reports_are_refused(string text, int daysFromToday)
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");

            Result result = await _dayReports.SaveAsync(alex.Id, Today.AddDays(daysFromToday), text, FivePmToday);

            Assert.False(result.Success);
            Assert.Empty(await _test.Db.DayReports.ToListAsync());
        }

        [Fact]
        public void Status_is_sent_missing_or_due()
        {
            var sameDay = new DayReport { SubmittedOn = FivePmToday };
            var nextDay = new DayReport { SubmittedOn = FivePmToday.AddDays(1) };

            Assert.Equal(DayReportStatus.Sent, DayReportService.StatusOf(Today, sameDay, Today.AddDays(3)));
            Assert.Equal(DayReportStatus.Sent, DayReportService.StatusOf(Today, nextDay, Today.AddDays(3))); // sending it later is fine
            Assert.Equal(DayReportStatus.Missing, DayReportService.StatusOf(Today.AddDays(-1), null, Today));
            Assert.Equal(DayReportStatus.Due, DayReportService.StatusOf(Today, null, Today));
        }

        [Fact]
        public void Lines_drop_blanks_and_bullets()
        {
            Assert.Equal(new[] { "Emails", "Front desk", "Inventory" },
                DayReportService.Lines("- Emails\n\n* Front desk\n  • Inventory  \n"));
        }

        [Fact]
        public async Task Reports_track_each_day_someone_worked()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(-2), T(9), T(17), isRecurring: false); // Wed: sent
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(-1), T(9), T(12), isRecurring: false); // Thu: never sent
            await _schedule.AddShiftAsync(alex.Id, Today, T(9), T(13), isRecurring: false);             // Fri: still due
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(3), T(9), T(13), isRecurring: false);  // next Mon: not yet
            await _dayReports.SaveAsync(alex.Id, Today.AddDays(-2), "Wednesday things", FivePmToday.AddDays(-2));

            HoursReport report = await _reports.GetAsync(_test.Group.Id, Today.AddDays(-4), Today.AddDays(4), null);

            var byDay = report.DayReports.ToDictionary(r => r.Date, r => r.Status);
            Assert.Equal(3, byDay.Count); // future days aren't counted
            Assert.Equal(DayReportStatus.Sent, byDay[Today.AddDays(-2)]);
            Assert.Equal(DayReportStatus.Missing, byDay[Today.AddDays(-1)]);
            Assert.Equal(DayReportStatus.Due, byDay[Today]);
            Assert.Equal(8, report.DayReports.Single(r => r.Date == Today.AddDays(-2)).Hours);
        }

        [Fact]
        public async Task Days_before_anyone_sent_a_report_are_not_counted_as_missing()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(-3), T(9), T(17), isRecurring: false); // Tue: before day reports began
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(-2), T(9), T(17), isRecurring: false); // Wed: the first report
            await _schedule.AddShiftAsync(alex.Id, Today.AddDays(-1), T(9), T(17), isRecurring: false); // Thu: missing
            await _dayReports.SaveAsync(alex.Id, Today.AddDays(-2), "First one", FivePmToday.AddDays(-2));

            HoursReport report = await _reports.GetAsync(_test.Group.Id, Today.AddDays(-4), Today, null);

            Assert.DoesNotContain(report.DayReports, r => r.Date == Today.AddDays(-3));
            Assert.Equal(DayReportStatus.Missing, report.DayReports.Single(r => r.Date == Today.AddDays(-1)).Status);
        }

        [Fact]
        public async Task A_report_for_a_day_without_hours_still_shows()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _dayReports.SaveAsync(alex.Id, Today.AddDays(-1), "Covered for Sam", FivePmToday.AddDays(-1));

            HoursReport report = await _reports.GetAsync(_test.Group.Id, Today.AddDays(-4), Today, null);

            DayReportRow row = Assert.Single(report.DayReports);
            Assert.Equal(0, row.Hours);
            Assert.Equal(DayReportStatus.Sent, row.Status);
        }

        [Fact]
        public async Task Other_groups_reports_are_not_included()
        {
            Group other = await _test.AddGroupAsync("Other");
            Employee stranger = await _test.AddEmployeeAsync("Stranger", group: other);
            await _dayReports.SaveAsync(stranger.Id, Today, "Their day", FivePmToday);

            Assert.Empty(await _dayReports.GetRangeAsync(_test.Group.Id, Today.AddDays(-7), Today));
        }

        [Fact]
        public async Task Deleting_the_group_deletes_its_reports()
        {
            Group doomed = await _test.AddGroupAsync("Doomed");
            Employee alex = await _test.AddEmployeeAsync("Alex", group: doomed);
            await _dayReports.SaveAsync(alex.Id, Today, "Last day", FivePmToday);

            await new GroupService(_test.Factory).DeleteAsync(doomed.Id);

            Assert.Empty(await _test.Db.DayReports.ToListAsync());
        }
        // ---------- linking to Tasks cards ----------

        private async Task<int> CardAsync(string title, Group group = null)
        {
            var (result, id) = await new TaskService(_test.Factory).CreateAsync((group ?? _test.Group).Id,
                new TaskInput(title, Entities.Enums.StoryStyle.FreeText, "Story", null, null, null, null, null, []));
            Assert.True(result.Success);
            return id;
        }

        [Fact]
        public async Task A_report_can_list_the_cards_worked_on()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            int stock = await CardAsync("Stock room");
            int phones = await CardAsync("Phone list");

            await _dayReports.SaveAsync(alex.Id, Today, "Busy day", FivePmToday, [stock, phones]);
            DayReport saved = await _dayReports.GetAsync(alex.Id, Today);
            Assert.Equal(new[] { "Phone list", "Stock room" }, saved.Cards.Select(c => c.TaskCard.Title).OrderBy(t => t));

            // Changing the list replaces it; leaving it out keeps it
            await _dayReports.SaveAsync(alex.Id, Today, "Busy day", FivePmToday, [phones]);
            await _dayReports.SaveAsync(alex.Id, Today, "Busy day, edited", FivePmToday);
            Assert.Equal("Phone list", Assert.Single((await _dayReports.GetAsync(alex.Id, Today)).Cards).TaskCard.Title);
        }

        [Fact]
        public async Task Another_group_s_cards_cannot_be_listed()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Group other = await _test.AddGroupAsync("Other");
            int theirs = await CardAsync("Their card", other);

            await _dayReports.SaveAsync(alex.Id, Today, "Busy day", FivePmToday, [theirs]);

            Assert.Empty((await _dayReports.GetAsync(alex.Id, Today)).Cards);
        }

        [Fact]
        public async Task Deleting_a_card_takes_it_off_reports()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            int stock = await CardAsync("Stock room");
            await _dayReports.SaveAsync(alex.Id, Today, "Busy day", FivePmToday, [stock]);

            await new TaskService(_test.Factory).DeleteAsync(_test.Group.Id, stock,
                new TaskActor("boss", "Windy", IsSupervisor: true, FivePmToday));

            DayReport report = await _dayReports.GetAsync(alex.Id, Today);
            Assert.Equal("Busy day", report.Text);
            Assert.Empty(report.Cards);
        }

        [Fact]
        public async Task Someone_s_open_cards_are_listed_furthest_along_first()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            var tasks = new TaskService(_test.Factory);
            var boss = new TaskActor("boss", "Windy", IsSupervisor: true, FivePmToday);
            var (_, backlog) = await tasks.CreateAsync(_test.Group.Id, new TaskInput("In backlog", Entities.Enums.StoryStyle.FreeText, "s", null, null, null, null, null, [alex.Id]));
            var (_, review) = await tasks.CreateAsync(_test.Group.Id, new TaskInput("In review", Entities.Enums.StoryStyle.FreeText, "s", null, null, null, null, null, [alex.Id]));
            var (_, notMine) = await tasks.CreateAsync(_test.Group.Id, new TaskInput("Not mine", Entities.Enums.StoryStyle.FreeText, "s", null, null, null, null, null, []));
            await tasks.ApproveStoryAsync(_test.Group.Id, review, boss);
            await tasks.MoveAsync(_test.Group.Id, review, Entities.Enums.TaskColumn.Review, 0);

            var mine = await tasks.GetCardsForPersonAsync(_test.Group.Id, alex.Id);

            Assert.Equal(new[] { "In review", "In backlog" }, mine.Select(c => c.Title));
        }

    }
}
