using System;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Each group's saved meeting locations.</summary>
    public class LocationTests : IDisposable
    {
        private readonly TestDatabase _test = new();
        private readonly LocationService _locations;

        public LocationTests()
        {
            _locations = new LocationService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        [Fact]
        public async Task Locations_are_listed_a_to_z()
        {
            await _locations.AddAsync(_test.Group.Id, "Room 214");
            await _locations.AddAsync(_test.Group.Id, "break room");
            await _locations.AddAsync(_test.Group.Id, "  Library office  ");

            Assert.Equal(new[] { "break room", "Library office", "Room 214" },
                (await _locations.GetAsync(_test.Group.Id)).Select(l => l.Name));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("ROOM 214")] // already there, just different capitals
        public async Task Blank_or_repeated_locations_are_refused(string name)
        {
            await _locations.AddAsync(_test.Group.Id, "Room 214");

            Result result = await _locations.AddAsync(_test.Group.Id, name);

            Assert.False(result.Success);
            Assert.Single(await _locations.GetAsync(_test.Group.Id));
        }

        [Fact]
        public async Task Each_group_has_its_own_list()
        {
            Group other = await _test.AddGroupAsync("Library");
            await _locations.AddAsync(_test.Group.Id, "Room 214");
            await _locations.AddAsync(other.Id, "Room 214"); // the same name is fine in another group
            MeetingLocation theirs = Assert.Single(await _locations.GetAsync(other.Id));

            // You can't remove another group's location
            Assert.False((await _locations.RemoveAsync(_test.Group.Id, theirs.Id)).Success);
            Assert.Single(await _locations.GetAsync(other.Id));

            Assert.True((await _locations.RemoveAsync(other.Id, theirs.Id)).Success);
            Assert.Empty(await _locations.GetAsync(other.Id));
            Assert.Single(await _locations.GetAsync(_test.Group.Id));
        }

        [Fact]
        public async Task Deleting_a_group_removes_its_locations()
        {
            Group doomed = await _test.AddGroupAsync("Old team");
            await _locations.AddAsync(doomed.Id, "Room 1");
            await _locations.AddAsync(_test.Group.Id, "Room 2");

            await new GroupService(_test.Factory).DeleteAsync(doomed.Id);

            Assert.Empty(await _locations.GetAsync(doomed.Id));
            Assert.Single(await _locations.GetAsync(_test.Group.Id));
        }
    }
}
