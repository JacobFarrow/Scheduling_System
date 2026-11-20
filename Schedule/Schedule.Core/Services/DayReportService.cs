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
    /// <summary>Where a day's report stands.</summary>
    public enum DayReportStatus
    {
        /// <summary>Sent (whenever it was sent: it doesn't matter if it was later).</summary>
        Sent,

        /// <summary>A day they worked that has passed, with no report.</summary>
        Missing,

        /// <summary>Today, not sent yet (there's still time).</summary>
        Due
    }

    /// <summary>
    /// Day reports: at the end of a day they worked, people list what they did. Supervisors see them on the
    /// Team page (hover over someone's hours) and in Reports, which also tracks who sent theirs and when.
    /// </summary>
    public class DayReportService
    {
        public const int MaxLength = 4000;

        private readonly IApplicationDbContextFactory _dbFactory;

        public DayReportService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>Someone's report for a day, or null if they haven't sent one.</summary>
        public async Task<DayReport> GetAsync(int employeeId, DateOnly date)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.DayReports.AsNoTracking().FirstOrDefaultAsync(r => r.EmployeeId == employeeId && r.Date == date);
        }

        /// <summary>
        /// A group's reports between <paramref name="from"/> and <paramref name="to"/> (both included), with who wrote them.
        /// Pass <paramref name="employeeId"/> for one person's.
        /// </summary>
        public async Task<List<DayReport>> GetRangeAsync(int groupId, DateOnly from, DateOnly to, int? employeeId = null)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            IQueryable<DayReport> query = db.DayReports.AsNoTracking()
                .Include(r => r.Employee)
                .Where(r => r.Employee.GroupId == groupId && r.Date >= from && r.Date <= to);
            if (employeeId != null)
            {
                query = query.Where(r => r.EmployeeId == employeeId);
            }
            return await query.OrderBy(r => r.Date).ThenBy(r => r.Employee.Name).ToListAsync();
        }

        /// <summary>
        /// The first day anyone in the group sent a report for: when tracking started. Days before it don't count
        /// as missing, because day reports didn't exist yet. Null if nobody has sent one.
        /// </summary>
        public async Task<DateOnly?> GetFirstDateAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.DayReports.Where(r => r.Employee.GroupId == groupId)
                .OrderBy(r => r.Date).Select(r => (DateOnly?)r.Date).FirstOrDefaultAsync();
        }

        /// <summary>
        /// Sends someone's report for a day, or updates it if they already sent one (it keeps the time it was first sent).
        /// </summary>
        public async Task<Result> SaveAsync(int employeeId, DateOnly date, string text, DateTimeOffset now)
        {
            text = Tidy(text);
            if (text.Length == 0)
            {
                return Result.Fail("Write at least one thing you did.");
            }
            if (text.Length > MaxLength)
            {
                return Result.Fail($"That's a bit long. Keep it under {MaxLength} characters.");
            }
            if (date > DateOnly.FromDateTime(now.DateTime))
            {
                return Result.Fail("That day hasn't happened yet.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            if (!await db.Employees.AnyAsync(e => e.Id == employeeId))
            {
                return Result.Fail("That person could not be found.");
            }

            DayReport existing = await db.DayReports.FirstOrDefaultAsync(r => r.EmployeeId == employeeId && r.Date == date);
            if (existing == null)
            {
                db.DayReports.Add(new DayReport { EmployeeId = employeeId, Date = date, Text = text, SubmittedOn = now });
            }
            else
            {
                existing.Text = text;
            }

            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Sent, missing or still due, for a day someone worked.</summary>
        public static DayReportStatus StatusOf(DateOnly date, DayReport report, DateOnly today)
        {
            if (report != null)
            {
                return DayReportStatus.Sent;
            }
            return date < today ? DayReportStatus.Missing : DayReportStatus.Due;
        }

        /// <summary>The report's lines, without blanks or leading bullets (people often paste "- did this").</summary>
        public static List<string> Lines(string text) => (text ?? "")
            .Split('\n')
            .Select(l => l.Trim().TrimStart('-', '*', '•', '·').Trim())
            .Where(l => l.Length > 0)
            .ToList();

        // Tidy line endings and trim, but keep the lines as they were typed
        private static string Tidy(string text) =>
            string.Join("\n", (text ?? "").Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd())).Trim();
    }
}
