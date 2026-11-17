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
/// Works out the signed-in person's current group. Employees have just one. Supervisors can be in several and
/// switch between them (the choice is remembered on their account, so it's the same on every device).
/// Every page uses this so it only ever shows its own group's data.
/// <para>
/// It's looked up once per browser tab and remembered. The header and the page both ask for it as a page opens,
/// so it's loaded one at a time (the sign-in system's database connection can only do one thing at once).
/// </para>
/// </summary>
public class GroupContext(
    AuthenticationStateProvider authStateProvider,
    UserManager<AppUser> users,
    EmployeeService employees) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CurrentGroup? _current;
    private AppUser? _user;
    private bool _loaded;

    /// <summary>The current group, or null if the person isn't in any group (e.g. they've been removed).</summary>
    public async Task<CurrentGroup?> GetAsync()
    {
        await EnsureLoadedAsync();
        return _current;
    }

    /// <summary>The signed-in person's account (name, email, photo, preferences), or null if signed out.</summary>
    public async Task<AppUser?> GetUserAsync()
    {
        await EnsureLoadedAsync();
        return _user;
    }

    /// <summary>Forget what was loaded, so the next request reads it fresh (e.g. after a profile change).</summary>
    public void Reload() => _loaded = false;

    private async Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return;
        }

        await _gate.WaitAsync();
        try
        {
            if (_loaded)
            {
                return; // someone else loaded it while we waited
            }

            _current = null;
            _user = null;

            string userId = ClaimsHelper.UserId((await authStateProvider.GetAuthenticationStateAsync()).User);
            if (!string.IsNullOrEmpty(userId))
            {
                _user = await users.FindByIdAsync(userId);

                List<Employee> memberships = (await employees.GetMembershipsAsync(userId))
                    .Where(m => m.IsActive)
                    .OrderBy(m => m.Group.Name)
                    .ToList();

                if (memberships.Count > 0)
                {
                    Employee me = memberships.FirstOrDefault(m => m.GroupId == _user?.CurrentGroupId) ?? memberships[0];
                    _current = new CurrentGroup(me.Group, me, memberships.Select(m => m.Group).ToList());
                }
            }

            _loaded = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Changes which group a supervisor is looking at. Reload the page afterwards.</summary>
    public async Task<bool> SwitchAsync(int groupId)
    {
        await _gate.WaitAsync();
        try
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
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
