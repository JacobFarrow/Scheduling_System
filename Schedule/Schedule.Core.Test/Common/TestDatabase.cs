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
    /// so it's fast and disappears when the test ends.
    /// </summary>
    public sealed class TestDatabase : IDisposable
    {
        private readonly SqliteConnection _connection;

        public ApplicationDbContext Db { get; }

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
        }

        public async Task<Employee> AddEmployeeAsync(string name, bool isBoss = false, bool isActive = true)
        {
            var employee = new Employee
            {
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
