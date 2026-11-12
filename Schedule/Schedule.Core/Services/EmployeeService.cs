using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Services
{
    public class EmployeeService
    {
        private readonly IApplicationDbContext _db;

        public EmployeeService(IApplicationDbContext db)
        {
            _db = db;
        }

        /// <summary>The person linked to a sign-in account, or null.</summary>
        public Task<Employee> GetByUserIdAsync(string userId) =>
            _db.Employees.FirstOrDefaultAsync(e => e.UserId == userId);

        public Task<Employee> GetAsync(int employeeId) =>
            _db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);

        /// <summary>Adds the person record for a new sign-in account.</summary>
        public async Task<Employee> CreateAsync(string userId, string name, bool isBoss)
        {
            var employee = new Employee { UserId = userId, Name = name.Trim(), IsBoss = isBoss };
            _db.Employees.Add(employee);
            await _db.SaveChangesAsync();
            return employee;
        }

        /// <summary>Changes someone's name, boss status or whether they're still on the team.</summary>
        public async Task UpdateAsync(Employee employee, string name, bool isBoss, bool isActive)
        {
            employee.Name = name.Trim();
            employee.IsBoss = isBoss;
            employee.IsActive = isActive;
            await _db.SaveChangesAsync();
        }

        /// <summary>Everyone currently on the team (not bosses), sorted by name.</summary>
        public Task<List<Employee>> GetTeamAsync() =>
            _db.Employees.Where(e => e.IsActive && !e.IsBoss).OrderBy(e => e.Name).ToListAsync();

        /// <summary>Everyone who isn't a boss, including people who have left (for looking back).</summary>
        public Task<List<Employee>> GetAllStaffAsync() =>
            _db.Employees.Where(e => !e.IsBoss).OrderBy(e => e.Name).ToListAsync();

        /// <summary>Everyone, bosses included (for the People page).</summary>
        public Task<List<Employee>> GetEveryoneAsync() =>
            _db.Employees.OrderBy(e => e.Name).ToListAsync();
    }
}
