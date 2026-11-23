using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Services
{
    /// <summary>
    /// Adds notifications as part of another change (they're saved together with it). The person doing the change is
    /// left out automatically when it's saved, so nobody is notified about what they did themselves.
    /// </summary>
    public static class Notify
    {
        public const int MaxText = 300;
        public const int MaxDetail = 160;

        /// <summary>Notifies these people (active members of the group only; anyone listed twice gets one).</summary>
        public static async Task PeopleAsync(IApplicationDbContext db, int groupId, IEnumerable<int> employeeIds,
            NotificationKind kind, string text, string link, string detail = null)
        {
            List<int> ids = employeeIds.Distinct().ToList();
            if (ids.Count == 0)
            {
                return;
            }
            var people = await db.Employees
                .Where(e => e.GroupId == groupId && e.IsActive && ids.Contains(e.Id))
                .Select(e => new { e.Id, e.UserId })
                .ToListAsync();
            foreach (var p in people)
            {
                db.Notifications.Add(new Notification
                {
                    GroupId = groupId,
                    EmployeeId = p.Id,
                    RecipientUserId = p.UserId,
                    Kind = kind,
                    Text = Clip(text, MaxText),
                    Detail = string.IsNullOrWhiteSpace(detail) ? null : Clip(detail.Trim(), MaxDetail),
                    Link = link
                });
            }
        }

        /// <summary>Notifies the group's supervisors.</summary>
        public static async Task SupervisorsAsync(IApplicationDbContext db, int groupId, NotificationKind kind, string text,
            string link, string detail = null) =>
            await PeopleAsync(db, groupId,
                await db.Employees.Where(e => e.GroupId == groupId && e.IsActive && e.IsBoss).Select(e => e.Id).ToListAsync(),
                kind, text, link, detail);

        /// <summary>Notifies everyone in the group.</summary>
        public static async Task EveryoneAsync(IApplicationDbContext db, int groupId, NotificationKind kind, string text,
            string link, string detail = null) =>
            await PeopleAsync(db, groupId,
                await db.Employees.Where(e => e.GroupId == groupId && e.IsActive).Select(e => e.Id).ToListAsync(),
                kind, text, link, detail);

        /// <summary>The person in the group with this sign-in account (e.g. whoever wrote a card), or null.</summary>
        public static async Task<int?> EmployeeForUserAsync(IApplicationDbContext db, int groupId, string userId) =>
            userId == null
                ? null
                : await db.Employees.Where(e => e.GroupId == groupId && e.UserId == userId).Select(e => (int?)e.Id).FirstOrDefaultAsync();

        // ---------- @mentions ----------

        // "@Ruben" or "@Ruben.Dawagne" / "@Ruben_Dawagne" for a full name
        private static readonly Regex MentionPattern = new(@"(?<![\w@])@([\p{L}][\p{L}'\-]*(?:[._][\p{L}][\p{L}'\-]*)*)", RegexOptions.Compiled);

        /// <summary>
        /// Who is @mentioned in some text: "@Ruben" matches anyone whose first name is Ruben, and
        /// "@Ruben.Dawagne" (or "@Ruben_Dawagne") matches the full name. Not case-sensitive.
        /// </summary>
        public static async Task<List<int>> MentionedAsync(IApplicationDbContext db, int groupId, string text)
        {
            List<string> handles = MentionPattern.Matches(text ?? "")
                .Select(m => m.Groups[1].Value.Replace('_', ' ').Replace('.', ' ').ToLowerInvariant())
                .Distinct()
                .ToList();
            if (handles.Count == 0)
            {
                return [];
            }

            var people = await db.Employees.Where(e => e.GroupId == groupId && e.IsActive)
                .Select(e => new { e.Id, e.Name })
                .ToListAsync();
            return people
                .Where(p => handles.Any(h => Handles(p.Name).Contains(h)))
                .Select(p => p.Id)
                .ToList();
        }

        /// <summary>The ways someone can be mentioned: their first name and their full name.</summary>
        private static IEnumerable<string> Handles(string name)
        {
            string full = Regex.Replace((name ?? "").Trim().ToLowerInvariant(), @"\s+", " ");
            yield return full;
            yield return full.Split(' ')[0];
        }

        /// <summary>How to mention someone in text: "@Ruben", or "@Ruben.Dawagne" if another person shares the first name.</summary>
        public static string HandleFor(string name, IEnumerable<string> everyonesNames)
        {
            string[] parts = Regex.Split((name ?? "").Trim(), @"\s+");
            string first = parts[0];
            bool shared = everyonesNames.Count(n => string.Equals(Regex.Split((n ?? "").Trim(), @"\s+")[0], first,
                System.StringComparison.OrdinalIgnoreCase)) > 1;
            return "@" + (shared ? string.Join(".", parts) : first);
        }

        private static string Clip(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
    }
}
