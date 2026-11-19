using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Schedule.Core.Entities.Enums;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Services
{
    /// <summary>What a supervisor typed into the announcement pop-up.</summary>
    public record AnnouncementInput(string Message, AnnouncementKind Kind, DateOnly StartsOn, DateOnly EndsOn);

    /// <summary>
    /// Banners for the whole group ("Office closed Friday"). Supervisors post them; everyone in the group sees them
    /// at the top of every page between the start and end dates.
    /// </summary>
    public class AnnouncementService
    {
        public const int MaxLength = 300;

        /// <summary>An announcement can't run longer than this (so old ones don't hang around forever).</summary>
        public const int MaxDays = 366;

        private readonly IApplicationDbContextFactory _dbFactory;

        public AnnouncementService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>The banners to show today: most important first, then the soonest to start.</summary>
        public async Task<List<Announcement>> GetCurrentAsync(int groupId, DateOnly today)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<Announcement> current = await db.Announcements
                .Where(a => a.GroupId == groupId && a.StartsOn <= today && a.EndsOn >= today)
                .ToListAsync();
            return current.OrderByDescending(a => a.Kind == AnnouncementKind.Important).ThenBy(a => a.StartsOn).ThenBy(a => a.Id).ToList();
        }

        /// <summary>Everything showing now or later (for the list on the Home page), soonest first.</summary>
        public async Task<List<Announcement>> GetCurrentAndUpcomingAsync(int groupId, DateOnly today)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.Announcements
                .Where(a => a.GroupId == groupId && a.EndsOn >= today)
                .OrderBy(a => a.StartsOn).ThenBy(a => a.EndsOn).ThenBy(a => a.Id)
                .ToListAsync();
        }

        public async Task<Result> AddAsync(int groupId, AnnouncementInput input, DateOnly today)
        {
            Result check = Check(input, today);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            db.Announcements.Add(new Announcement
            {
                GroupId = groupId,
                Message = input.Message.Trim(),
                Kind = input.Kind,
                StartsOn = input.StartsOn,
                EndsOn = input.EndsOn
            });
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        public async Task<Result> UpdateAsync(int groupId, int announcementId, AnnouncementInput input, DateOnly today)
        {
            Result check = Check(input, today);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            Announcement stored = await db.Announcements.FirstOrDefaultAsync(a => a.Id == announcementId && a.GroupId == groupId);
            if (stored == null)
            {
                return Result.Fail("That announcement could not be found. It may have been deleted.");
            }

            stored.Message = input.Message.Trim();
            stored.Kind = input.Kind;
            stored.StartsOn = input.StartsOn;
            stored.EndsOn = input.EndsOn;
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        public async Task<Result> DeleteAsync(int groupId, int announcementId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Announcement stored = await db.Announcements.FirstOrDefaultAsync(a => a.Id == announcementId && a.GroupId == groupId);
            if (stored == null)
            {
                return Result.Fail("That announcement could not be found. It may have been deleted.");
            }

            db.Announcements.Remove(stored);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        private static Result Check(AnnouncementInput input, DateOnly today)
        {
            string message = input.Message?.Trim() ?? "";
            if (message.Length == 0)
            {
                return Result.Fail("Type the announcement.");
            }
            if (message.Length > MaxLength)
            {
                return Result.Fail($"Keep it under {MaxLength} characters.");
            }
            if (input.EndsOn < input.StartsOn)
            {
                return Result.Fail("The last day can't be before the first day.");
            }
            if (input.EndsOn < today)
            {
                return Result.Fail("The last day has already passed, so nobody would see it.");
            }
            if (input.EndsOn.DayNumber - input.StartsOn.DayNumber >= MaxDays)
            {
                return Result.Fail("An announcement can show for up to a year.");
            }
            return Result.Ok();
        }
    }
}
