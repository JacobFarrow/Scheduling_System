using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Services
{
    /// <summary>
    /// People in groups. An employee is in one group; a supervisor can be in several
    /// (one <see cref="Employee"/> row per group, all with the same <see cref="Employee.UserId"/>).
    /// </summary>
    public class EmployeeService
    {
        private readonly IApplicationDbContext _db;

        public EmployeeService(IApplicationDbContext db)
        {
            _db = db;
        }

        /// <summary>The person in a specific group, or null if they're not in it.</summary>
        public Task<Employee> GetMembershipAsync(string userId, int groupId) =>
            _db.Employees.FirstOrDefaultAsync(e => e.UserId == userId && e.GroupId == groupId);

        /// <summary>All the groups' rows for one account (an employee has one; a supervisor may have several).</summary>
        public Task<List<Employee>> GetMembershipsAsync(string userId) =>
            _db.Employees.Include(e => e.Group).Where(e => e.UserId == userId).ToListAsync();

        /// <summary>Someone in a group by their id (null if they're in a different group).</summary>
        public Task<Employee> GetAsync(int groupId, int employeeId) =>
            _db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId && e.GroupId == groupId);

        /// <summary>Adds someone to a group.</summary>
        public async Task<Employee> CreateAsync(int groupId, string userId, string name, bool isBoss)
        {
            var employee = new Employee { GroupId = groupId, UserId = userId, Name = name.Trim(), IsBoss = isBoss };
            _db.Employees.Add(employee);
            await _db.SaveChangesAsync();
            return employee;
        }

        /// <summary>Changes someone's boss status or whether they're still in the group.</summary>
        public async Task UpdateAsync(Employee employee, bool isBoss, bool isActive)
        {
            employee.IsBoss = isBoss;
            employee.IsActive = isActive;
            await _db.SaveChangesAsync();
        }

        /// <summary>Renames someone in every group they're in.</summary>
        public async Task RenameAsync(string userId, string name)
        {
            foreach (Employee e in await _db.Employees.Where(e => e.UserId == userId).ToListAsync())
            {
                e.Name = name.Trim();
            }
            await _db.SaveChangesAsync();
        }

        /// <summary>Changes someone's profile colour and photo in every group they're in.</summary>
        public async Task UpdateLookAsync(string userId, string color, string photoVersion)
        {
            foreach (Employee e in await _db.Employees.Where(e => e.UserId == userId).ToListAsync())
            {
                e.Color = color;
                e.PhotoVersion = photoVersion;
            }
            await _db.SaveChangesAsync();
        }

        /// <summary>Everyone currently on the group's team (supervisors included), sorted by name.</summary>
        public Task<List<Employee>> GetTeamAsync(int groupId) =>
            _db.Employees.Where(e => e.GroupId == groupId && e.IsActive).OrderBy(e => e.Name).ToListAsync();

        /// <summary>Everyone who has been in the group, including people who have left (for looking back).</summary>
        public Task<List<Employee>> GetAllStaffAsync(int groupId) =>
            _db.Employees.Where(e => e.GroupId == groupId).OrderBy(e => e.Name).ToListAsync();

        /// <summary>Everyone in the group, supervisors included (for the People page).</summary>
        public Task<List<Employee>> GetEveryoneAsync(int groupId) =>
            _db.Employees.Where(e => e.GroupId == groupId).OrderBy(e => e.Name).ToListAsync();
    }
}
