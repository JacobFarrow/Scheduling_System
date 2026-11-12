using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Byui.Schedule.Core.Services
{
    public class EmployeeService
    {
        private readonly IApplicationDbContext _db;

        public EmployeeService(IApplicationDbContext db)
        {
            _db = db;
        }

        /// <summary>
        /// Finds the person with this I-Number, creating them if this is their first visit.
        /// Also keeps their name and boss status up to date with what their login says.
        /// </summary>
        public async Task<Employee> GetOrCreateAsync(string inumber, string name, bool isBoss)
        {
            Employee employee = await _db.Employees.FirstOrDefaultAsync(e => e.INumber == inumber);

            if (employee == null)
            {
                employee = new Employee { INumber = inumber, Name = name, IsBoss = isBoss };
                _db.Employees.Add(employee);
                await _db.SaveChangesAsync();
                return employee;
            }

            bool changed = false;
            if (!string.IsNullOrWhiteSpace(name) && employee.Name != name)
            {
                employee.Name = name;
                changed = true;
            }
            if (employee.IsBoss != isBoss)
            {
                employee.IsBoss = isBoss;
                changed = true;
            }
            if (changed)
            {
                await _db.SaveChangesAsync();
            }

            return employee;
        }

        /// <summary>Everyone currently on the team (not bosses), sorted by name.</summary>
        public Task<List<Employee>> GetTeamAsync() =>
            _db.Employees.Where(e => e.IsActive && !e.IsBoss).OrderBy(e => e.Name).ToListAsync();

        /// <summary>Everyone who isn't a boss, including people who have left (for looking back).</summary>
        public Task<List<Employee>> GetAllStaffAsync() =>
            _db.Employees.Where(e => !e.IsBoss).OrderBy(e => e.Name).ToListAsync();

        public Task<Employee> GetAsync(int employeeId) =>
            _db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
    }
}
