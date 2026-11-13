using Schedule.BlazorWebApp.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Infrastructure.Identity;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;

namespace Schedule.BlazorWebApp.Services;

/// <summary>Which group the signed-in person is looking at, and who they are in it.</summary>
public record CurrentGroup(Group Group, Employee Me, IReadOnlyList<Group> MyGroups);

/// <summary>
/// Works out the signed-in person's current group. Coworkers have just one. Supervisors can be in several and
/// switch between them (the choice is remembered on their account, so it's the same on every device).
/// Every page uses this so it only ever shows its own group's data.
/// </summary>
public class GroupContext(
    AuthenticationStateProvider authStateProvider,
    UserManager<AppUser> users,
    EmployeeService employees)
{
    private CurrentGroup? _current;
    private bool _loaded;

    /// <summary>The current group, or null if the person isn't in any group (e.g. they've been removed).</summary>
    public async Task<CurrentGroup?> GetAsync()
    {
        if (_loaded)
        {
            return _current;
        }

        string userId = ClaimsHelper.UserId((await authStateProvider.GetAuthenticationStateAsync()).User);
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        List<Employee> memberships = (await employees.GetMembershipsAsync(userId))
            .Where(m => m.IsActive)
            .OrderBy(m => m.Group.Name)
            .ToList();

        if (memberships.Count > 0)
        {
            AppUser? user = await users.FindByIdAsync(userId);
            Employee me = memberships.FirstOrDefault(m => m.GroupId == user?.CurrentGroupId) ?? memberships[0];
            _current = new CurrentGroup(me.Group, me, memberships.Select(m => m.Group).ToList());
        }

        _loaded = true;
        return _current;
    }

    /// <summary>Changes which group a supervisor is looking at. Reload the page afterwards.</summary>
    public async Task<bool> SwitchAsync(int groupId)
    {
        string userId = ClaimsHelper.UserId((await authStateProvider.GetAuthenticationStateAsync()).User);
        Employee? membership = await employees.GetMembershipAsync(userId, groupId);
        AppUser? user = await users.FindByIdAsync(userId);
        if (membership is not { IsActive: true } || user == null)
        {
            return false;
        }

        user.CurrentGroupId = groupId;
        await users.UpdateAsync(user);
        _loaded = false;
        return true;
    }
}
