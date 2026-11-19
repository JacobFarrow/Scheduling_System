using System;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Group announcements: the banners supervisors post.</summary>
    public class AnnouncementTests : IDisposable
    {
        private static readonly DateOnly Today = new(2026, 11, 19); // a Thursday

        private readonly TestDatabase _test = new();
        private readonly AnnouncementService _announcements;

        public AnnouncementTests()
        {
            _announcements = new AnnouncementService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private Task<Result> AddAsync(string message, int startsIn, int endsIn, AnnouncementKind kind = AnnouncementKind.Info, Group group = null) =>
            _announcements.AddAsync((group ?? _test.Group).Id,
                new AnnouncementInput(message, kind, Today.AddDays(startsIn), Today.AddDays(endsIn)), Today);

        [Fact]
        public async Task Only_announcements_running_today_are_current()
        {
            await AddAsync("Running now", -2, 3);
            await AddAsync("Last day today", -5, 0);
            await AddAsync("Starts tomorrow", 1, 4);

            var current = await _announcements.GetCurrentAsync(_test.Group.Id, Today);

            Assert.Equal(new[] { "Last day today", "Running now" }, current.Select(a => a.Message));
        }

        [Fact]
        public async Task Important_ones_come_first()
        {
            await AddAsync("Fyi", -3, 3);
            await AddAsync("Closed", 0, 0, AnnouncementKind.Important);

            var current = await _announcements.GetCurrentAsync(_test.Group.Id, Today);

            Assert.Equal("Closed", current[0].Message);
        }

        [Fact]
        public async Task Upcoming_list_includes_future_but_not_finished_ones()
        {
            await AddAsync("Now", 0, 2);
            await AddAsync("Later", 10, 12);
            _test.Db.Announcements.Add(new Announcement
            {
                GroupId = _test.Group.Id, Message = "Old", StartsOn = Today.AddDays(-9), EndsOn = Today.AddDays(-1)
            });
            await _test.Db.SaveChangesAsync();

            var list = await _announcements.GetCurrentAndUpcomingAsync(_test.Group.Id, Today);

            Assert.Equal(new[] { "Now", "Later" }, list.Select(a => a.Message));
        }

        [Fact]
        public async Task Other_groups_announcements_are_not_shown()
        {
            Group other = await _test.AddGroupAsync("Other");
            await AddAsync("Theirs", 0, 1, group: other);

            Assert.Empty(await _announcements.GetCurrentAsync(_test.Group.Id, Today));
        }

        [Theory]
        [InlineData("", 0, 1)]     // no message
        [InlineData("Hi", 3, 1)]   // ends before it starts
        [InlineData("Hi", -5, -1)] // already over
        [InlineData("Hi", 0, 400)] // too long
        public async Task Bad_announcements_are_refused(string message, int startsIn, int endsIn)
        {
            Result result = await AddAsync(message, startsIn, endsIn);

            Assert.False(result.Success);
            Assert.Empty(_test.Db.Announcements);
        }

        [Fact]
        public async Task Can_change_and_delete_one()
        {
            await AddAsync("Typo", 0, 1);
            int id = _test.Db.Announcements.Single().Id;

            Result changed = await _announcements.UpdateAsync(_test.Group.Id, id,
                new AnnouncementInput("Fixed", AnnouncementKind.Event, Today, Today.AddDays(2)), Today);
            Assert.True(changed.Success);
            Announcement stored = _test.Db.Announcements.Single();
            Assert.Equal("Fixed", stored.Message);
            Assert.Equal(AnnouncementKind.Event, stored.Kind);

            Assert.True((await _announcements.DeleteAsync(_test.Group.Id, id)).Success);
            Assert.Empty(_test.Db.Announcements);
        }

        // The test database marks everything as posted by "unit-test-user"
        private const string Poster = "unit-test-user";

        [Fact]
        public async Task A_coworker_can_change_and_delete_their_own()
        {
            await AddAsync("Mine", 0, 1);
            int id = _test.Db.Announcements.Single().Id;

            Result changed = await _announcements.UpdateAsync(_test.Group.Id, id,
                new AnnouncementInput("Mine, fixed", AnnouncementKind.Info, Today, Today), Today, onlyIfCreatedBy: Poster);
            Assert.True(changed.Success);
            Assert.Equal("Mine, fixed", _test.Db.Announcements.Single().Message);

            Assert.True((await _announcements.DeleteAsync(_test.Group.Id, id, onlyIfCreatedBy: Poster)).Success);
            Assert.Empty(_test.Db.Announcements);
        }

        [Fact]
        public async Task A_coworker_cannot_change_or_delete_someone_elses()
        {
            await AddAsync("A supervisor's", 0, 1);
            int id = _test.Db.Announcements.Single().Id;

            Result changed = await _announcements.UpdateAsync(_test.Group.Id, id,
                new AnnouncementInput("Hijacked", AnnouncementKind.Info, Today, Today), Today, onlyIfCreatedBy: "someone-else");
            Result deleted = await _announcements.DeleteAsync(_test.Group.Id, id, onlyIfCreatedBy: "someone-else");

            Assert.False(changed.Success);
            Assert.False(deleted.Success);
            Assert.Equal("A supervisor's", _test.Db.Announcements.Single().Message);
        }

        [Fact]
        public async Task A_supervisor_can_change_and_delete_anyones()
        {
            await AddAsync("A coworker's", 0, 1);
            int id = _test.Db.Announcements.Single().Id;

            // Supervisors pass no "only if created by", so any announcement in the group is theirs to manage
            Result changed = await _announcements.UpdateAsync(_test.Group.Id, id,
                new AnnouncementInput("Tidied up", AnnouncementKind.Event, Today, Today), Today);
            Assert.True(changed.Success);

            Assert.True((await _announcements.DeleteAsync(_test.Group.Id, id)).Success);
            Assert.Empty(_test.Db.Announcements);
        }

        [Fact]
        public async Task Another_group_cannot_delete_it()
        {
            Group other = await _test.AddGroupAsync("Other");
            await AddAsync("Ours", 0, 1);
            int id = _test.Db.Announcements.Single().Id;

            Assert.False((await _announcements.DeleteAsync(other.Id, id)).Success);
            Assert.Single(_test.Db.Announcements);
        }
    }
}
