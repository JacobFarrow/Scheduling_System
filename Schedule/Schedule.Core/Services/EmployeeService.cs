using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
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
        private readonly IApplicationDbContextFactory _dbFactory;

        public EmployeeService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>The person in a specific group, or null if they're not in it.</summary>
        public async Task<Employee> GetMembershipAsync(string userId, int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Employees.FirstOrDefaultAsync(e => e.UserId == userId && e.GroupId == groupId);
        }

        /// <summary>All the groups' rows for one account (an employee has one; a supervisor may have several).</summary>
        public async Task<List<Employee>> GetMembershipsAsync(string userId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Employees.Include(e => e.Group).Where(e => e.UserId == userId).ToListAsync();
        }

        /// <summary>Someone in a group by their id (null if they're in a different group).</summary>
        public async Task<Employee> GetAsync(int groupId, int employeeId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId && e.GroupId == groupId);
        }

        /// <summary>Adds someone to a group.</summary>
        public async Task<Employee> CreateAsync(int groupId, string userId, string name, bool isBoss)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            var employee = new Employee { GroupId = groupId, UserId = userId, Name = name.Trim(), IsBoss = isBoss };
            db.Employees.Add(employee);
            await db.SaveChangesAsync();
            return employee;
        }

        /// <summary>Changes someone's supervisor status or whether they're still in the group.</summary>
        public async Task UpdateAsync(Employee employee, bool isBoss, bool isActive)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Employee stored = await db.Employees.FirstOrDefaultAsync(e => e.Id == employee.Id);
            if (stored == null)
            {
                return;
            }

            if (stored.IsActive != isActive)
            {
                stored.RemovedOn = isActive ? null : DateTimeOffset.UtcNow;
            }
            stored.IsBoss = isBoss;
            stored.IsActive = isActive;
            await db.SaveChangesAsync();

            // Keep the caller's copy in step
            employee.IsBoss = isBoss;
            employee.IsActive = isActive;
            employee.RemovedOn = stored.RemovedOn;
        }

        /// <summary>
        /// Puts someone (back) in a group with a clean slate: in the group again with this name and role, and none of
        /// their old hours or meetings from <paramref name="today"/> on. Their past hours stay, so Reports still add up.
        /// Someone who was never in the group is simply added.
        /// </summary>
        public async Task<Employee> ReturnAsync(int groupId, string userId, string name, bool isBoss, DateOnly today)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Employee employee = await db.Employees.FirstOrDefaultAsync(e => e.UserId == userId && e.GroupId == groupId);
            if (employee == null)
            {
                employee = new Employee { GroupId = groupId, UserId = userId, Name = name.Trim(), IsBoss = isBoss };
                db.Employees.Add(employee);
                await db.SaveChangesAsync();
                return employee;
            }

            employee.Name = name.Trim();
            employee.IsBoss = isBoss;
            employee.IsActive = true;
            employee.RemovedOn = null;
            employee.TeamId = null; // a clean slate: a supervisor puts them in a team again

            // Old hours from today on: one-off blocks go, weekly ones stop yesterday
            List<Shift> upcoming = await db.Shifts
                .Where(s => s.EmployeeId == employee.Id &&
                            (s.Date >= today || (s.IsRecurring && (s.RepeatUntil == null || s.RepeatUntil >= today))))
                .ToListAsync();
            foreach (Shift shift in upcoming)
            {
                if (shift.Date >= today)
                {
                    db.Shifts.Remove(shift);
                }
                else
                {
                    shift.RepeatUntil = today.AddDays(-1);
                }
            }

            // ...and they're taken off meetings from today on
            db.MeetingAttendees.RemoveRange(await db.MeetingAttendees
                .Where(a => a.EmployeeId == employee.Id && a.Meeting.Date >= today)
                .ToListAsync());

            await db.SaveChangesAsync();
            return employee;
        }

        /// <summary>Renames someone in every group they're in.</summary>
        public async Task RenameAsync(string userId, string name)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            foreach (Employee e in await db.Employees.Where(e => e.UserId == userId).ToListAsync())
            {
                e.Name = name.Trim();
            }
            await db.SaveChangesAsync();
        }

        /// <summary>Changes someone's profile colour and photo in every group they're in.</summary>
        public async Task UpdateLookAsync(string userId, string color, string photoVersion)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            foreach (Employee e in await db.Employees.Where(e => e.UserId == userId).ToListAsync())
            {
                e.Color = color;
                e.PhotoVersion = photoVersion;
            }
            await db.SaveChangesAsync();
        }

        /// <summary>
        /// Sets someone's birthday in all their groups (null month and day to remove it). February 29 is allowed.
        /// </summary>
        public async Task<Result> SetBirthdayAsync(string userId, int? month, int? day)
        {
            if (month == null || day == null)
            {
                month = null;
                day = null;
            }
            else if (!HolidayService.IsValidBirthday(month.Value, day.Value))
            {
                return Result.Fail("That isn't a real date.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            foreach (Employee e in await db.Employees.Where(e => e.UserId == userId).ToListAsync())
            {
                e.BirthMonth = month;
                e.BirthDay = day;
            }
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Everyone currently on the group's team (supervisors included), sorted by name.</summary>
        public async Task<List<Employee>> GetTeamAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Employees.Where(e => e.GroupId == groupId && e.IsActive).OrderBy(e => e.Name).ToListAsync();
        }

        /// <summary>Everyone who has been in the group, including people who have left (for looking back).</summary>
        public async Task<List<Employee>> GetAllStaffAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Employees.Where(e => e.GroupId == groupId).OrderBy(e => e.Name).ToListAsync();
        }

        /// <summary>Everyone in the group, supervisors included (for the People page).</summary>
        public async Task<List<Employee>> GetEveryoneAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Employees.Where(e => e.GroupId == groupId).OrderBy(e => e.Name).ToListAsync();
        }
    }
}
