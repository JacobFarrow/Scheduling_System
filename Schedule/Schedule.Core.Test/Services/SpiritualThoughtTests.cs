using System;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Core.Test.Common;
using Xunit;

namespace Schedule.Core.Test.Services
{
    /// <summary>The weekly spiritual thought and what people did about it.</summary>
    public class SpiritualThoughtTests : IDisposable
    {
        private static readonly DateOnly Monday = new(2026, 11, 23);

        // The test database marks everything as written by "unit-test-user"
        private const string Poster = "unit-test-user";

        private readonly TestDatabase _test = new();
        private readonly SpiritualThoughtService _thoughts;

        public SpiritualThoughtTests()
        {
            _thoughts = new SpiritualThoughtService(_test.Factory);
        }

        public void Dispose() => _test.Dispose();

        private Task<SpiritualThought> WeekAsync() => _thoughts.GetWeekAsync(_test.Group.Id, Monday);

        [Fact]
        public async Task A_thought_is_saved_for_its_week_and_any_day_counts_as_that_week()
        {
            Employee giver = await _test.AddEmployeeAsync("Ruben");

            var result = await _thoughts.SaveAsync(_test.Group.Id, Monday.AddDays(2),
                new ThoughtInput(" Be still ", "Take five quiet minutes each day", giver.Id), Poster, isSupervisor: false);

            Assert.True(result.Success, result.Error);
            SpiritualThought week = await WeekAsync();
            Assert.Equal("Be still", week.Thought);
            Assert.Equal("Take five quiet minutes each day", week.Invitation);
            Assert.Equal("Ruben", week.GivenBy.Name);
        }

        [Fact]
        public async Task Saving_again_changes_the_weeks_thought_instead_of_adding_another()
        {
            await _thoughts.SaveAsync(_test.Group.Id, Monday, new ThoughtInput("First", null, null), Poster, false);
            await _thoughts.SaveAsync(_test.Group.Id, Monday, new ThoughtInput("Second", null, null), Poster, false);

            Assert.Equal("Second", (await WeekAsync()).Thought);
            Assert.Single(_test.Db.SpiritualThoughts);
        }

        [Fact]
        public async Task Only_the_poster_or_a_supervisor_can_change_or_remove_it()
        {
            await _thoughts.SaveAsync(_test.Group.Id, Monday, new ThoughtInput("Mine", null, null), Poster, false);
            int id = (await WeekAsync()).Id;

            Assert.False((await _thoughts.SaveAsync(_test.Group.Id, Monday, new ThoughtInput("Changed", null, null), "someone-else", false)).Success);
            Assert.True((await _thoughts.SaveAsync(_test.Group.Id, Monday, new ThoughtInput("Changed", null, null), "boss", true)).Success);
            Assert.False((await _thoughts.DeleteAsync(_test.Group.Id, id, "someone-else", false)).Success);
            Assert.True((await _thoughts.DeleteAsync(_test.Group.Id, id, "boss", true)).Success);
            Assert.Null(await WeekAsync());
        }

        [Fact]
        public async Task A_thought_needs_text()
        {
            Assert.False((await _thoughts.SaveAsync(_test.Group.Id, Monday, new ThoughtInput("  ", "Do good", null), Poster, false)).Success);
        }

        [Fact]
        public async Task People_write_what_they_did_and_manage_their_own_notes()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            Employee sam = await _test.AddEmployeeAsync("Sam");
            await _thoughts.SaveAsync(_test.Group.Id, Monday, new ThoughtInput("Serve someone", null, null), Poster, false);
            int id = (await WeekAsync()).Id;

            Assert.True((await _thoughts.AddResponseAsync(_test.Group.Id, id, alex.Id, "Helped a coworker move desks")).Success);
            Assert.True((await _thoughts.AddResponseAsync(_test.Group.Id, id, sam.Id, "Brought donuts")).Success);
            Assert.False((await _thoughts.AddResponseAsync(_test.Group.Id, id, sam.Id, " ")).Success);

            SpiritualThought week = await WeekAsync();
            Assert.Equal(new[] { "Alex", "Sam" }, week.Responses.Select(r => r.Employee.Name));

            int alexNote = week.Responses[0].Id;
            Assert.False((await _thoughts.UpdateResponseAsync(_test.Group.Id, alexNote, sam.Id, "Not mine")).Success);
            Assert.True((await _thoughts.UpdateResponseAsync(_test.Group.Id, alexNote, alex.Id, "Helped two coworkers")).Success);
            Assert.False((await _thoughts.DeleteResponseAsync(_test.Group.Id, alexNote, sam.Id, false)).Success);
            Assert.True((await _thoughts.DeleteResponseAsync(_test.Group.Id, week.Responses[1].Id, null, true)).Success);

            week = await WeekAsync();
            Assert.Equal("Helped two coworkers", Assert.Single(week.Responses).Text);
        }

        [Fact]
        public async Task Removing_a_thought_removes_its_notes_and_earlier_weeks_are_listed_newest_first()
        {
            Employee alex = await _test.AddEmployeeAsync("Alex");
            await _thoughts.SaveAsync(_test.Group.Id, Monday.AddDays(-14), new ThoughtInput("Two weeks ago", null, null), Poster, false);
            await _thoughts.SaveAsync(_test.Group.Id, Monday.AddDays(-7), new ThoughtInput("Last week", null, null), Poster, false);
            await _thoughts.SaveAsync(_test.Group.Id, Monday, new ThoughtInput("This week", null, null), Poster, false);

            var earlier = await _thoughts.GetEarlierAsync(_test.Group.Id, Monday);
            Assert.Equal(new[] { "Last week", "Two weeks ago" }, earlier.Select(t => t.Thought));

            int id = (await WeekAsync()).Id;
            await _thoughts.AddResponseAsync(_test.Group.Id, id, alex.Id, "Did it");
            Assert.True((await _thoughts.DeleteAsync(_test.Group.Id, id, Poster, false)).Success);
            Assert.Empty(_test.Db.ThoughtResponses);
        }

        [Fact]
        public async Task Other_groups_cant_see_or_write_on_a_thought()
        {
            Group other = await _test.AddGroupAsync("Other team");
            Employee outsider = await _test.AddEmployeeAsync("Outsider", group: other);
            await _thoughts.SaveAsync(_test.Group.Id, Monday, new ThoughtInput("Ours", null, null), Poster, false);
            int id = (await WeekAsync()).Id;

            Assert.Null(await _thoughts.GetWeekAsync(other.Id, Monday));
            Assert.False((await _thoughts.AddResponseAsync(other.Id, id, outsider.Id, "Sneaky")).Success);
            Assert.False((await _thoughts.AddResponseAsync(_test.Group.Id, id, outsider.Id, "Sneaky")).Success);
        }
    }
}
