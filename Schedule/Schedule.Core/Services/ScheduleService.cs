using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Byui.Schedule.Core.Services
{
    /// <summary>
    /// Everything to do with an employee's working hours.
    /// </summary>
    public class ScheduleService
    {
        private readonly IApplicationDbContext _db;

        public ScheduleService(IApplicationDbContext db)
        {
            _db = db;
        }

        /// <summary>
        /// The employee's normal weekly pattern, sorted by day then start time.
        /// </summary>
        public async Task<List<DefaultShift>> GetDefaultShiftsAsync(int employeeId)
        {
            return await _db.DefaultShifts
                .Where(s => s.EmployeeId == employeeId)
                .OrderBy(s => s.DayOfWeek)
                .ThenBy(s => s.StartTime)
                .ToListAsync();
        }

        /// <summary>
        /// Adds a block of hours to the employee's normal week.
        /// </summary>
        public async Task<Result> AddDefaultShiftAsync(int employeeId, DayOfWeek day, TimeOnly start, TimeOnly end)
        {
            if (end <= start)
            {
                return Result.Fail("End time must be after the start time.");
            }

            List<DefaultShift> sameDay = await _db.DefaultShifts
                .Where(s => s.EmployeeId == employeeId && s.DayOfWeek == day)
                .ToListAsync();

            // Two blocks overlap if one starts before the other ends (and vice versa)
            if (sameDay.Any(s => start < s.EndTime && s.StartTime < end))
            {
                return Result.Fail("That overlaps with hours you already have on this day.");
            }

            _db.DefaultShifts.Add(new DefaultShift
            {
                EmployeeId = employeeId,
                DayOfWeek = day,
                StartTime = start,
                EndTime = end
            });
            await _db.SaveChangesAsync();

            return Result.Ok();
        }

        /// <summary>
        /// Removes a block of hours. Only works if the shift belongs to this employee.
        /// </summary>
        public async Task<Result> DeleteDefaultShiftAsync(int employeeId, int shiftId)
        {
            DefaultShift shift = await _db.DefaultShifts
                .FirstOrDefaultAsync(s => s.Id == shiftId && s.EmployeeId == employeeId);

            if (shift == null)
            {
                return Result.Fail("That shift could not be found.");
            }

            _db.DefaultShifts.Remove(shift);
            await _db.SaveChangesAsync();

            return Result.Ok();
        }
    }
}
