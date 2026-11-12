using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Byui.Schedule.Core.Services
{
    /// <summary>
    /// Meetings and events that bosses add.
    /// </summary>
    public class MeetingService
    {
        private readonly IApplicationDbContext _db;

        public MeetingService(IApplicationDbContext db)
        {
            _db = db;
        }

        /// <summary>
        /// Meetings in the week starting <paramref name="weekStart"/>, with their attendees.
        /// Pass <paramref name="attendeeId"/> to only get meetings that person is invited to;
        /// leave it empty to get every meeting (for bosses).
        /// </summary>
        public Task<List<Meeting>> GetWeekAsync(DateOnly weekStart, int? attendeeId)
        {
            weekStart = ScheduleService.WeekStartOf(weekStart);
            DateOnly weekEnd = weekStart.AddDays(6);

            IQueryable<Meeting> query = _db.Meetings
                .Include(m => m.Attendees).ThenInclude(a => a.Employee)
                .Where(m => m.Date >= weekStart && m.Date <= weekEnd);

            if (attendeeId != null)
            {
                query = query.Where(m => m.Attendees.Any(a => a.EmployeeId == attendeeId));
            }

            return query.OrderBy(m => m.Date).ThenBy(m => m.StartTime).ToListAsync();
        }
    }
}
