using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Schedule.Infrastructure.Persistence;

namespace Schedule.Core.Test.Common
{
    /// <summary>
    /// A brand-new, empty database for one test. It's SQLite (same as the real app) but kept in memory,
    /// so it's fast and disappears when the test ends. It starts with one group, <see cref="Group"/>.
    /// </summary>
    public sealed class TestDatabase : IDisposable, IApplicationDbContextFactory
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<ApplicationDbContext> _options;

        /// <summary>
        /// For setting up and checking test data directly. It doesn't remember what it has read, so it always sees
        /// what the services saved.
        /// </summary>
        public ApplicationDbContext Db { get; }

        /// <summary>Give this to the services: like the real app, each job gets its own connection.</summary>
        public IApplicationDbContextFactory Factory => this;

        /// <summary>The group people are added to unless a test says otherwise.</summary>
        public Group Group { get; }

        public TestDatabase()
        {
            // An in-memory SQLite database lives as long as this connection stays open
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            _options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(_connection)
                .Options;

            Db = new ApplicationDbContext(_options, new UnitTestClock(), new UnitTestCurrentUserService());
            Db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
            Db.Database.EnsureCreated();

            Group = AddGroupAsync("Test group").GetAwaiter().GetResult();
        }

        IApplicationDbContext IApplicationDbContextFactory.Create() =>
            new ApplicationDbContext(_options, new UnitTestClock(), new UnitTestCurrentUserService());

        public async Task<Group> AddGroupAsync(string name)
        {
            var group = new Group { Name = name, JoinCode = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant() };
            Db.Groups.Add(group);
            await Db.SaveChangesAsync();
            return group;
        }

        /// <summary>
        /// Skips a card in Review past its peer and team reviews, straight to the supervisor review (for tests about
        /// finishing cards rather than the review steps).
        /// </summary>
        public Task ReadyForSupervisorAsync(int cardId) =>
            Db.TaskCards.Where(t => t.Id == cardId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReviewStage, Schedule.Core.Entities.Enums.ReviewStage.Supervisor));

        public async Task<Employee> AddEmployeeAsync(string name, bool isBoss = false, bool isActive = true, Group group = null)
        {
            var employee = new Employee
            {
                GroupId = (group ?? Group).Id,
                UserId = Guid.NewGuid().ToString(),
                Name = name,
                IsBoss = isBoss,
                IsActive = isActive
            };
            Db.Employees.Add(employee);
            await Db.SaveChangesAsync();
            return employee;
        }

        public void Dispose()
        {
            Db.Dispose();
            _connection.Dispose();
        }
    }
}
