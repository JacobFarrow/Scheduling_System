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
    /// The bell in the header: someone's notifications, newest first, and marking them as read.
    /// Read notifications older than <see cref="KeepReadDays"/> days are tidied away.
    /// </summary>
    public class NotificationService
    {
        public const int KeepReadDays = 60;

        private readonly IApplicationDbContextFactory _dbFactory;
        private readonly IClock _clock;

        public NotificationService(IApplicationDbContextFactory dbFactory, IClock clock)
        {
            _dbFactory = dbFactory;
            _clock = clock;
        }

        /// <summary>Someone's latest notifications, newest first.</summary>
        public async Task<List<Notification>> GetAsync(int employeeId, int count = 40)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Notifications.AsNoTracking()
                .Where(n => n.EmployeeId == employeeId)
                .OrderByDescending(n => n.Id)
                .Take(count)
                .ToListAsync();
        }

        public async Task<int> UnreadCountAsync(int employeeId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Notifications.CountAsync(n => n.EmployeeId == employeeId && n.ReadOn == null);
        }

        /// <summary>Marks one as read (only the person it's for can).</summary>
        public async Task MarkReadAsync(int employeeId, int notificationId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Notification n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == notificationId && x.EmployeeId == employeeId);
            if (n != null && n.ReadOn == null)
            {
                n.ReadOn = _clock.Now;
                await db.SaveChangesAsync();
            }
        }

        /// <summary>Marks all of someone's notifications as read, and tidies away old read ones.</summary>
        public async Task MarkAllReadAsync(int employeeId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            DateTimeOffset now = _clock.Now;
            List<Notification> unread = await db.Notifications.Where(n => n.EmployeeId == employeeId && n.ReadOn == null).ToListAsync();
            foreach (Notification n in unread)
            {
                n.ReadOn = now;
            }

            DateTimeOffset cutoff = now.AddDays(-KeepReadDays);
            List<Notification> old = (await db.Notifications.Where(n => n.EmployeeId == employeeId && n.ReadOn != null).ToListAsync())
                .Where(n => n.CreatedOn < cutoff)
                .ToList();
            db.Notifications.RemoveRange(old);
            await db.SaveChangesAsync();
        }
    }
}
