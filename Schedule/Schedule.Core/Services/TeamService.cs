using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Services
{
    /// <summary>
    /// Smaller teams inside a group. Supervisors make, rename, recolour and delete them, and put people in them
    /// (one team each, or none). The People page only lets supervisors call the changing methods.
    /// </summary>
    public class TeamService
    {
        public const int MaxName = 60;

        /// <summary>The colours a team can have (the same set as projects on the board).</summary>
        public static IReadOnlyList<string> Colors => TaskService.ProjectColors;

        /// <summary>A team and how many people (still in the group) are in it.</summary>
        public record TeamSummary(int Id, string Name, string Color, int Members);

        private readonly IApplicationDbContextFactory _dbFactory;

        public TeamService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>The group's teams, A to Z.</summary>
        public async Task<List<TeamSummary>> GetAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            var teams = await db.WorkTeams.AsNoTracking()
                .Where(t => t.GroupId == groupId)
                .Select(t => new { t.Id, t.Name, t.Color, Members = t.Members.Count(m => m.IsActive) })
                .ToListAsync();
            return teams
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .Select(t => new TeamSummary(t.Id, t.Name, t.Color, t.Members))
                .ToList();
        }

        public async Task<(Result Result, int TeamId)> AddAsync(int groupId, string name, string color)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Result check = await CheckNameAsync(db, groupId, null, ref name);
            if (!check.Success)
            {
                return (check, 0);
            }

            var team = new WorkTeam { GroupId = groupId, Name = name, Color = ColorOrDefault(color) };
            db.WorkTeams.Add(team);
            await db.SaveChangesAsync();
            return (Result.Ok(), team.Id);
        }

        /// <summary>Renames or recolours a team.</summary>
        public async Task<Result> UpdateAsync(int groupId, int teamId, string name, string color)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            WorkTeam team = await db.WorkTeams.FirstOrDefaultAsync(t => t.Id == teamId && t.GroupId == groupId);
            if (team == null)
            {
                return Result.Fail("That team could not be found.");
            }
            Result check = await CheckNameAsync(db, groupId, teamId, ref name);
            if (!check.Success)
            {
                return check;
            }

            team.Name = name;
            team.Color = ColorOrDefault(color);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Deletes a team. Its people stay in the group, just without a team.</summary>
        public async Task<Result> DeleteAsync(int groupId, int teamId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            WorkTeam team = await db.WorkTeams.FirstOrDefaultAsync(t => t.Id == teamId && t.GroupId == groupId);
            if (team == null)
            {
                return Result.Fail("That team could not be found.");
            }

            foreach (Employee e in await db.Employees.Where(e => e.TeamId == teamId).ToListAsync())
            {
                e.TeamId = null;
            }
            db.WorkTeams.Remove(team);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Puts someone in a team, moves them to another, or takes them out (<paramref name="teamId"/> null).</summary>
        public async Task<Result> AssignAsync(int groupId, int employeeId, int? teamId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Employee person = await db.Employees.FirstOrDefaultAsync(e => e.Id == employeeId && e.GroupId == groupId);
            if (person == null)
            {
                return Result.Fail("That person could not be found.");
            }
            if (teamId is int id && !await db.WorkTeams.AnyAsync(t => t.Id == id && t.GroupId == groupId))
            {
                return Result.Fail("That team could not be found. It may have just been deleted.");
            }

            person.TeamId = teamId;
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        private static Task<Result> CheckNameAsync(IApplicationDbContext db, int groupId, int? exceptId, ref string name)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0)
            {
                return Task.FromResult(Result.Fail("Give the team a name."));
            }
            if (name.Length > MaxName)
            {
                return Task.FromResult(Result.Fail($"Keep the team name under {MaxName} characters."));
            }
            return NameFreeAsync(db, groupId, exceptId, name);
        }

        private static async Task<Result> NameFreeAsync(IApplicationDbContext db, int groupId, int? exceptId, string name)
        {
            List<string> taken = await db.WorkTeams
                .Where(t => t.GroupId == groupId && t.Id != (exceptId ?? 0))
                .Select(t => t.Name)
                .ToListAsync();
            return taken.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
                ? Result.Fail($"There's already a team called \"{name}\".")
                : Result.Ok();
        }

        private static string ColorOrDefault(string color) =>
            color != null && Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$") ? color.ToLowerInvariant() : Colors[0];
    }
}
