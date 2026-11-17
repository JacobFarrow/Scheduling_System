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
    /// Each group's saved meeting locations (the quick picks in the meeting pop-up). Supervisors manage the list.
    /// </summary>
    public class LocationService
    {
        public const int MaxLength = 100;

        private readonly IApplicationDbContextFactory _dbFactory;

        public LocationService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>The group's saved locations, A to Z.</summary>
        public async Task<List<MeetingLocation>> GetAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return (await db.MeetingLocations.Where(l => l.GroupId == groupId).ToListAsync())
                .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public async Task<Result> AddAsync(int groupId, string name)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0)
            {
                return Result.Fail("Type the location's name.");
            }
            if (name.Length > MaxLength)
            {
                return Result.Fail($"Keep it under {MaxLength} characters.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            List<string> existing = await db.MeetingLocations.Where(l => l.GroupId == groupId).Select(l => l.Name).ToListAsync();
            if (existing.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            {
                return Result.Fail($"\"{name}\" is already on the list.");
            }

            db.MeetingLocations.Add(new MeetingLocation { GroupId = groupId, Name = name });
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Takes a location off the list. Meetings already using it keep their location.</summary>
        public async Task<Result> RemoveAsync(int groupId, int locationId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            MeetingLocation location = await db.MeetingLocations.FirstOrDefaultAsync(l => l.Id == locationId && l.GroupId == groupId);
            if (location == null)
            {
                return Result.Fail("That location could not be found.");
            }

            db.MeetingLocations.Remove(location);
            await db.SaveChangesAsync();
            return Result.Ok();
        }
    }
}
