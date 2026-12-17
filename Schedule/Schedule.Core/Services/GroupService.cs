using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Services
{
    /// <summary>
    /// Groups (teams): creating them, finding one by its join code, and replacing the code.
    /// </summary>
    public class GroupService
    {
        private readonly IApplicationDbContextFactory _dbFactory;

        public GroupService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        public async Task<Group> GetAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Groups.FirstOrDefaultAsync(g => g.Id == groupId);
        }

        /// <summary>The groups an account belongs to (and is still active in), by name.</summary>
        public async Task<List<Group>> GetForUserAsync(string userId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Groups
                .Where(g => g.Members.Any(m => m.UserId == userId && m.IsActive))
                .OrderBy(g => g.Name)
                .ToListAsync();
        }

        public async Task<(Result Result, Group Group)> CreateAsync(string name)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0)
            {
                return (Result.Fail("Give the group a name."), null);
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            var group = new Group { Name = name, JoinCode = await NewUniqueCodeAsync(db) };
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return (Result.Ok(), group);
        }

        /// <summary>Finds a group by its join code (not fussy about capitals, spaces or the dash).</summary>
        public async Task<Group> FindByCodeAsync(string code)
        {
            string normalized = Normalize(code);
            if (normalized.Length == 0)
            {
                return null;
            }
            string formatted = Format(normalized);
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Groups.FirstOrDefaultAsync(g => g.JoinCode == formatted);
        }

        /// <summary>Replaces a group's join code. The old one stops working straight away.</summary>
        public async Task<string> RegenerateCodeAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Group group = await db.Groups.FirstOrDefaultAsync(g => g.Id == groupId);
            if (group == null)
            {
                return null;
            }

            group.JoinCode = await NewUniqueCodeAsync(db);
            await db.SaveChangesAsync();
            return group.JoinCode;
        }

        public async Task<Result> RenameAsync(int groupId, string name)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0)
            {
                return Result.Fail("Give the group a name.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            Group group = await db.Groups.FirstOrDefaultAsync(g => g.Id == groupId);
            if (group == null)
            {
                return Result.Fail("That group could not be found.");
            }

            group.Name = name;
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// Deletes a group and everything in it: its people's hours, its meetings, saved locations and memberships.
        /// All or nothing. Returns the sign-in account ids of everyone who was in it (so their accounts can be tidied up).
        /// </summary>
        public async Task<List<string>> DeleteAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();

            // On Azure SQL the database retries after brief connection drops; the whole transaction has to be
            // inside the retry so it's repeated as one piece (on SQLite this just runs it once)
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync();

                List<string> userIds = await db.Employees
                    .Where(e => e.GroupId == groupId)
                    .Select(e => e.UserId)
                    .ToListAsync();

                await db.ShiftSkips.Where(k => k.Shift.Employee.GroupId == groupId).ExecuteDeleteAsync();
                await db.Shifts.Where(s => s.Employee.GroupId == groupId).ExecuteDeleteAsync();
                await db.MeetingAttendees.Where(a => a.Meeting.GroupId == groupId).ExecuteDeleteAsync();
                await db.Meetings.Where(m => m.GroupId == groupId).ExecuteDeleteAsync();
                await db.MeetingLocations.Where(l => l.GroupId == groupId).ExecuteDeleteAsync();
                await db.DayReportCards.Where(c => c.TaskCard.GroupId == groupId).ExecuteDeleteAsync();
                await db.TaskCardPeople.Where(p => p.TaskCard.GroupId == groupId).ExecuteDeleteAsync();
                await db.TaskChecklistItems.Where(i => i.TaskCard.GroupId == groupId).ExecuteDeleteAsync();
                await db.DocFeedback.Where(f => f.Doc.GroupId == groupId).ExecuteDeleteAsync();
                await db.DocVersions.Where(v => v.Doc.GroupId == groupId).ExecuteDeleteAsync();
                await db.Docs.Where(d => d.GroupId == groupId).ExecuteDeleteAsync();
                // Folders inside folders first, then the rest (each pass takes the ones nothing is inside)
                while (await db.DocFolders.Where(f => f.GroupId == groupId && !db.DocFolders.Any(c => c.ParentId == f.Id)).ExecuteDeleteAsync() > 0)
                {
                }
                await db.TaskAttachments.Where(a => a.TaskCard.GroupId == groupId).ExecuteDeleteAsync();
                await db.TaskComments.Where(c => c.TaskCard.GroupId == groupId).ExecuteDeleteAsync();
                await db.TaskEvents.Where(e => e.TaskCard.GroupId == groupId).ExecuteDeleteAsync();
                await db.TaskCards.Where(t => t.GroupId == groupId).ExecuteDeleteAsync();
                await db.TaskProjects.Where(p => p.GroupId == groupId).ExecuteDeleteAsync();
                await db.DayReports.Where(r => r.Employee.GroupId == groupId).ExecuteDeleteAsync();
                await db.ThoughtResponses.Where(r => r.SpiritualThought.GroupId == groupId).ExecuteDeleteAsync();
                await db.SpiritualThoughts.Where(t => t.GroupId == groupId).ExecuteDeleteAsync();
                await db.Announcements.Where(a => a.GroupId == groupId).ExecuteDeleteAsync();
                await db.Holidays.Where(h => h.GroupId == groupId).ExecuteDeleteAsync();
                await db.Notifications.Where(n => n.GroupId == groupId).ExecuteDeleteAsync();
                await db.Employees.Where(e => e.GroupId == groupId).ExecuteDeleteAsync();
                await db.WorkTeams.Where(t => t.GroupId == groupId).ExecuteDeleteAsync();
                await db.Groups.Where(g => g.Id == groupId).ExecuteDeleteAsync();

                await transaction.CommitAsync();
                return userIds;
            });
        }

        // ---------- join codes ----------

        // No look-alike characters (0/O, 1/I/L) so codes are easy to read out and type
        private const string CodeCharacters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        private static async Task<string> NewUniqueCodeAsync(IApplicationDbContext db)
        {
            string code;
            do
            {
                code = Format(RandomNumberGenerator.GetString(CodeCharacters, 8));
            }
            while (await db.Groups.AnyAsync(g => g.JoinCode == code));

            return code;
        }

        private static string Normalize(string code) =>
            new string((code ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

        private static string Format(string eightChars) =>
            eightChars.Length == 8 ? $"{eightChars[..4]}-{eightChars[4..]}" : eightChars;
    }
}
