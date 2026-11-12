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
        /// Finds the employee with this I-Number, creating them if this is their first visit.
        /// Also keeps their name up to date with what their login says.
        /// </summary>
        public async Task<Employee> GetOrCreateAsync(string inumber, string name)
        {
            Employee employee = await _db.Employees.FirstOrDefaultAsync(e => e.INumber == inumber);

            if (employee == null)
            {
                employee = new Employee { INumber = inumber, Name = name };
                _db.Employees.Add(employee);
                await _db.SaveChangesAsync();
            }
            else if (!string.IsNullOrWhiteSpace(name) && employee.Name != name)
            {
                employee.Name = name;
                await _db.SaveChangesAsync();
            }

            return employee;
        }

        /// <summary>Everyone currently on the team, sorted by name.</summary>
        public Task<List<Employee>> GetActiveAsync() =>
            _db.Employees.Where(e => e.IsActive).OrderBy(e => e.Name).ToListAsync();
    }
}
