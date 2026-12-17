using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>Smaller teams inside a group, and who is in each one.</summary>
    public class TeamTests : IDisposable
    {
        private readonly TestDatabase _test = new();
        private readonly TeamService _teams;

        public TeamTests()
        {
            _teams = new TeamService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private async Task<int> TeamAsync(string name, string color = "#0d9488")
        {
            var (result, id) = await _teams.AddAsync(_test.Group.Id, name, color);
            Assert.True(result.Success, result.Error);
            return id;
        }

        private async Task<int?> TeamOfAsync(Employee e) => (await _test.Db.Employees.SingleAsync(x => x.Id == e.Id)).TeamId;

        [Fact]
        public async Task Teams_are_listed_a_to_z_with_how_many_people_are_in_each()
        {
            int night = await TeamAsync("  Night crew ");
            await TeamAsync("day crew", "#DC2626");
            Employee ana = await _test.AddEmployeeAsync("Ana");
            Employee ben = await _test.AddEmployeeAsync("Ben");
            Employee gone = await _test.AddEmployeeAsync("Gone", isActive: false);
            foreach (Employee e in new[] { ana, ben, gone })
            {
                Assert.True((await _teams.AssignAsync(_test.Group.Id, e.Id, night)).Success);
            }

            var list = await _teams.GetAsync(_test.Group.Id);
            Assert.Equal(new[] { "day crew", "Night crew" }, list.Select(t => t.Name));
            Assert.Equal("#dc2626", list[0].Color);
            Assert.Equal(0, list[0].Members);
            Assert.Equal(2, list[1].Members); // people who were removed from the group don't count
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("NIGHT CREW")] // already there, just different capitals
        public async Task Blank_or_repeated_team_names_are_refused(string name)
        {
            await TeamAsync("Night crew");
            var (result, _) = await _teams.AddAsync(_test.Group.Id, name, null);
            Assert.False(result.Success);
            Assert.Single(await _teams.GetAsync(_test.Group.Id));
        }

        [Fact]
        public async Task A_team_can_be_renamed_and_recoloured_but_not_to_another_teams_name()
        {
            int night = await TeamAsync("Night crew");
            await TeamAsync("Day crew");

            Assert.False((await _teams.UpdateAsync(_test.Group.Id, night, "day crew", "#16a34a")).Success);
            Assert.True((await _teams.UpdateAsync(_test.Group.Id, night, "Evening crew", "#16a34a")).Success);
            Assert.True((await _teams.UpdateAsync(_test.Group.Id, night, "evening CREW", "#16a34a")).Success); // its own name is fine

            var team = (await _teams.GetAsync(_test.Group.Id)).Single(t => t.Id == night);
            Assert.Equal("evening CREW", team.Name);
            Assert.Equal("#16a34a", team.Color);
        }

        [Fact]
        public async Task People_can_be_moved_between_teams_or_taken_out()
        {
            int night = await TeamAsync("Night crew");
            int day = await TeamAsync("Day crew");
            Employee ana = await _test.AddEmployeeAsync("Ana");

            await _teams.AssignAsync(_test.Group.Id, ana.Id, night);
            Assert.Equal(night, await TeamOfAsync(ana));
            await _teams.AssignAsync(_test.Group.Id, ana.Id, day);
            Assert.Equal(day, await TeamOfAsync(ana));
            await _teams.AssignAsync(_test.Group.Id, ana.Id, null);
            Assert.Null(await TeamOfAsync(ana));
        }

        [Fact]
        public async Task Deleting_a_team_leaves_its_people_in_the_group_without_a_team()
        {
            int night = await TeamAsync("Night crew");
            Employee ana = await _test.AddEmployeeAsync("Ana");
            await _teams.AssignAsync(_test.Group.Id, ana.Id, night);

            Assert.True((await _teams.DeleteAsync(_test.Group.Id, night)).Success);

            Assert.Empty(await _teams.GetAsync(_test.Group.Id));
            Assert.Null(await TeamOfAsync(ana));
            Assert.True((await _test.Db.Employees.SingleAsync(e => e.Id == ana.Id)).IsActive);
        }

        [Fact]
        public async Task Teams_and_people_from_another_group_cant_be_used()
        {
            Group other = await _test.AddGroupAsync("Other group");
            var (_, theirTeam) = await _teams.AddAsync(other.Id, "Their team", null);
            Employee outsider = await _test.AddEmployeeAsync("Outsider", group: other);
            Employee ana = await _test.AddEmployeeAsync("Ana");
            int mine = await TeamAsync("My team");

            Assert.False((await _teams.AssignAsync(_test.Group.Id, ana.Id, theirTeam)).Success);
            Assert.False((await _teams.AssignAsync(_test.Group.Id, outsider.Id, mine)).Success);
            Assert.False((await _teams.UpdateAsync(_test.Group.Id, theirTeam, "Mine now", null)).Success);
            Assert.False((await _teams.DeleteAsync(_test.Group.Id, theirTeam)).Success);
            Assert.Single(await _teams.GetAsync(other.Id));
        }

        [Fact]
        public async Task Deleting_a_group_deletes_its_teams()
        {
            int night = await TeamAsync("Night crew");
            Employee ana = await _test.AddEmployeeAsync("Ana");
            await _teams.AssignAsync(_test.Group.Id, ana.Id, night);

            await new GroupService(_test.Factory).DeleteAsync(_test.Group.Id);

            Assert.False(await _test.Db.WorkTeams.AnyAsync());
        }
    }
}
