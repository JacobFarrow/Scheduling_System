using System;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Schedule.Core.Entities;
using Schedule.Infrastructure.Persistence;

namespace Schedule.Core.Test.Common
{
    /// <summary>
    /// A brand-new, empty database for one test. It's SQLite (same as the real app) but kept in memory,
    /// so it's fast and disappears when the test ends. It starts with one group, <see cref="Group"/>.
    /// </summary>
    public sealed class TestDatabase : IDisposable
    {
        private readonly SqliteConnection _connection;

        public ApplicationDbContext Db { get; }

        /// <summary>The group people are added to unless a test says otherwise.</summary>
        public Group Group { get; }

        public TestDatabase()
        {
            // An in-memory SQLite database lives as long as this connection stays open
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(_connection)
                .Options;

            Db = new ApplicationDbContext(options, new UnitTestClock(), new UnitTestCurrentUserService());
            Db.Database.EnsureCreated();

            Group = AddGroupAsync("Test group").GetAwaiter().GetResult();
        }

        public async Task<Group> AddGroupAsync(string name)
        {
            var group = new Group { Name = name, JoinCode = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant() };
            Db.Groups.Add(group);
            await Db.SaveChangesAsync();
            return group;
        }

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
