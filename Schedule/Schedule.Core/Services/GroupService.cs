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
        private readonly IApplicationDbContext _db;

        public GroupService(IApplicationDbContext db)
        {
            _db = db;
        }

        public Task<Group> GetAsync(int groupId) => _db.Groups.FirstOrDefaultAsync(g => g.Id == groupId);

        /// <summary>The groups an account belongs to (and is still active in), by name.</summary>
        public Task<List<Group>> GetForUserAsync(string userId) =>
            _db.Groups
                .Where(g => g.Members.Any(m => m.UserId == userId && m.IsActive))
                .OrderBy(g => g.Name)
                .ToListAsync();

        public async Task<(Result Result, Group Group)> CreateAsync(string name)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0)
            {
                return (Result.Fail("Give the group a name."), null);
            }

            var group = new Group { Name = name, JoinCode = await NewUniqueCodeAsync() };
            _db.Groups.Add(group);
            await _db.SaveChangesAsync();
            return (Result.Ok(), group);
        }

        /// <summary>Finds a group by its join code (not fussy about capitals, spaces or the dash).</summary>
        public Task<Group> FindByCodeAsync(string code)
        {
            string normalized = Normalize(code);
            if (normalized.Length == 0)
            {
                return Task.FromResult<Group>(null);
            }
            string formatted = Format(normalized);
            return _db.Groups.FirstOrDefaultAsync(g => g.JoinCode == formatted);
        }

        /// <summary>Replaces a group's join code. The old one stops working straight away.</summary>
        public async Task<string> RegenerateCodeAsync(int groupId)
        {
            Group group = await GetAsync(groupId);
            if (group == null)
            {
                return null;
            }

            group.JoinCode = await NewUniqueCodeAsync();
            await _db.SaveChangesAsync();
            return group.JoinCode;
        }

        public async Task<Result> RenameAsync(int groupId, string name)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0)
            {
                return Result.Fail("Give the group a name.");
            }

            Group group = await GetAsync(groupId);
            if (group == null)
            {
                return Result.Fail("That group could not be found.");
            }

            group.Name = name;
            await _db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>
        /// Deletes a group and everything in it: its people's hours, its meetings, saved locations and memberships.
        /// All or nothing. Returns the sign-in account ids of everyone who was in it (so their accounts can be tidied up).
        /// </summary>
        public async Task<List<string>> DeleteAsync(int groupId)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();

            List<string> userIds = await _db.Employees
                .Where(e => e.GroupId == groupId)
                .Select(e => e.UserId)
                .ToListAsync();

            await _db.ShiftSkips.Where(k => k.Shift.Employee.GroupId == groupId).ExecuteDeleteAsync();
            await _db.Shifts.Where(s => s.Employee.GroupId == groupId).ExecuteDeleteAsync();
            await _db.MeetingAttendees.Where(a => a.Meeting.GroupId == groupId).ExecuteDeleteAsync();
            await _db.Meetings.Where(m => m.GroupId == groupId).ExecuteDeleteAsync();
            await _db.MeetingLocations.Where(l => l.GroupId == groupId).ExecuteDeleteAsync();
            await _db.Employees.Where(e => e.GroupId == groupId).ExecuteDeleteAsync();
            await _db.Groups.Where(g => g.Id == groupId).ExecuteDeleteAsync();

            await transaction.CommitAsync();
            return userIds;
        }

        // ---------- join codes ----------

        // No look-alike characters (0/O, 1/I/L) so codes are easy to read out and type
        private const string CodeCharacters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        private async Task<string> NewUniqueCodeAsync()
        {
            string code;
            do
            {
                code = Format(RandomNumberGenerator.GetString(CodeCharacters, 8));
            }
            while (await _db.Groups.AnyAsync(g => g.JoinCode == code));

            return code;
        }

        private static string Normalize(string code) =>
            new string((code ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

        private static string Format(string eightChars) =>
            eightChars.Length == 8 ? $"{eightChars[..4]}-{eightChars[4..]}" : eightChars;
    }
}
