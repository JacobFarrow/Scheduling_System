using System.Security.Cryptography;
using Schedule.BlazorWebApp.Common;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Schedule.BlazorWebApp.Services;

/// <summary>One row on the People page: someone in the group plus their sign-in account.</summary>
public record PersonAccount(
    Employee Employee,
    string UserId,
    string Email,
    bool IsBoss,
    bool IsActive,
    bool MustChangePassword,
    DateTimeOffset? RemovedOn);

/// <summary>What happened when a supervisor added someone on the People page.</summary>
public record AddPersonResult(Result Result, string? TempPassword, bool AddedExistingSupervisor, bool CameBack = false);

/// <summary>
/// Everything to do with sign-in accounts and group membership: supervisor sign-up, adding people,
/// roles, password resets and removing people from a group.
/// </summary>
public class AccountService(
    UserManager<AppUser> users,
    RoleManager<IdentityRole> roles,
    EmployeeService employees,
    GroupService groups,
    IClock clock)
{
    /// <summary>Makes sure the Boss and Employee roles exist (run at startup).</summary>
    public async Task EnsureRolesAsync()
    {
        foreach (string role in Security.Roles.All)
        {
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole(role));
            }
        }
    }

    /// <summary>False until the very first account has been created.</summary>
    public Task<bool> AnyAccountsAsync() => users.Users.AnyAsync();

    // ---------- supervisor sign-up ----------

    /// <summary>
    /// A new supervisor signs themselves up and either creates a new group (<paramref name="newGroupName"/>)
    /// or joins an existing one with its code (<paramref name="joinCode"/>).
    /// </summary>
    public async Task<(Result Result, AppUser? User)> RegisterSupervisorAsync(
        string name, string email, string password, string? newGroupName, string? joinCode)
    {
        name = name?.Trim() ?? "";
        email = email?.Trim() ?? "";
        if (await users.FindByEmailAsync(email) != null)
        {
            return (Result.Fail("There's already an account with that email. Sign in instead, then join or create a group from the group menu."), null);
        }

        // Check the group first, so we don't create an account that can't go anywhere
        Group? existing = null;
        if (string.IsNullOrWhiteSpace(newGroupName))
        {
            existing = await groups.FindByCodeAsync(joinCode ?? "");
            if (existing == null)
            {
                return (Result.Fail("That group code wasn't found. Check it with a supervisor of that group."), null);
            }
        }

        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, DisplayName = name };
        IdentityResult created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return (Result.Fail(Describe(created)), null);
        }
        await users.AddToRoleAsync(user, Security.Roles.Boss);

        Group group = existing!;
        if (existing == null)
        {
            (Result made, Group newGroup) = await groups.CreateAsync(newGroupName!);
            if (!made.Success)
            {
                await users.DeleteAsync(user);
                return (made, null);
            }
            group = newGroup;
        }

        await employees.CreateAsync(group.Id, user.Id, name, isBoss: true);
        user.CurrentGroupId = group.Id;
        await users.UpdateAsync(user);

        return (Result.Ok(), user);
    }

    /// <summary>A signed-in supervisor joins another group with its code.</summary>
    public async Task<(Result Result, Group? Group)> JoinGroupAsync(string userId, string joinCode)
    {
        AppUser? user = await users.FindByIdAsync(userId);
        Group? group = await groups.FindByCodeAsync(joinCode);
        if (user == null || group == null)
        {
            return (Result.Fail("That group code wasn't found. Check it with a supervisor of that group."), null);
        }

        Employee? membership = await employees.GetMembershipAsync(userId, group.Id);
        if (membership is { IsActive: true })
        {
            return (Result.Fail($"You're already in {group.Name}."), null);
        }

        if (membership != null)
        {
            await employees.UpdateAsync(membership, isBoss: true, isActive: true);
        }
        else
        {
            await employees.CreateAsync(group.Id, userId, user.DisplayName, isBoss: true);
        }

        user.CurrentGroupId = group.Id;
        await users.UpdateAsync(user);
        return (Result.Ok(), group);
    }

    /// <summary>A signed-in supervisor creates another group (and becomes its supervisor).</summary>
    public async Task<(Result Result, Group? Group)> CreateGroupAsync(string userId, string groupName)
    {
        AppUser? user = await users.FindByIdAsync(userId);
        if (user == null)
        {
            return (Result.Fail("Your account could not be found."), null);
        }

        (Result made, Group group) = await groups.CreateAsync(groupName);
        if (!made.Success)
        {
            return (made, null);
        }

        await employees.CreateAsync(group.Id, userId, user.DisplayName, isBoss: true);
        user.CurrentGroupId = group.Id;
        await users.UpdateAsync(user);
        return (Result.Ok(), group);
    }

    /// <summary>
    /// A supervisor leaves a group. A group can't be left without a supervisor while it still has people in it.
    /// </summary>
    public async Task<Result> LeaveGroupAsync(int groupId, string userId)
    {
        Employee? me = await employees.GetMembershipAsync(userId, groupId);
        if (me is not { IsActive: true, IsBoss: true })
        {
            return Result.Fail("You're not a supervisor of that group.");
        }

        List<Employee> everyone = await employees.GetEveryoneAsync(groupId);
        bool otherSupervisors = everyone.Any(e => e.IsActive && e.IsBoss && e.UserId != userId);
        bool otherPeople = everyone.Any(e => e.IsActive && e.UserId != userId);

        if (!otherSupervisors && otherPeople)
        {
            return Result.Fail("You're the only supervisor of this group. Add another supervisor on the People page first, or delete the group.");
        }
        if (!otherPeople)
        {
            return Result.Fail("You're the only one in this group. Delete the group instead.");
        }

        await employees.UpdateAsync(me, isBoss: true, isActive: false);
        await PointAtAnotherGroupAsync(userId);
        return Result.Ok();
    }

    /// <summary>
    /// Deletes a group and everything in it. To make sure it's on purpose, the supervisor must type the group's name.
    /// Employees' accounts go too (an employee only belongs to one group). Supervisors keep their accounts.
    /// </summary>
    public async Task<Result> DeleteGroupAsync(int groupId, string currentUserId, string typedName)
    {
        Employee? me = await employees.GetMembershipAsync(currentUserId, groupId);
        Group? group = await groups.GetAsync(groupId);
        if (group == null || me is not { IsActive: true, IsBoss: true })
        {
            return Result.Fail("You're not a supervisor of that group.");
        }
        if (!string.Equals(typedName?.Trim(), group.Name, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Fail($"The name didn't match. Type \"{group.Name}\" exactly to delete it.");
        }

        List<string> memberIds = await groups.DeleteAsync(groupId);

        foreach (string userId in memberIds.Distinct())
        {
            AppUser? user = await users.FindByIdAsync(userId);
            if (user == null)
            {
                continue;
            }

            bool isSupervisor = await users.IsInRoleAsync(user, Security.Roles.Boss);
            bool inOtherGroups = (await employees.GetMembershipsAsync(userId)).Count > 0;

            if (!isSupervisor && !inOtherGroups)
            {
                await users.DeleteAsync(user);
            }
            else
            {
                await PointAtAnotherGroupAsync(userId);
                if (userId != currentUserId)
                {
                    // Make their open pages notice the change
                    await users.UpdateSecurityStampAsync(user);
                }
            }
        }

        return Result.Ok();
    }

    /// <summary>After leaving or deleting a group, show the person one of their other groups (or none).</summary>
    private async Task PointAtAnotherGroupAsync(string userId)
    {
        AppUser? user = await users.FindByIdAsync(userId);
        if (user == null)
        {
            return;
        }

        user.CurrentGroupId = (await employees.GetMembershipsAsync(userId))
            .Where(m => m.IsActive)
            .OrderBy(m => m.Group.Name)
            .Select(m => (int?)m.GroupId)
            .FirstOrDefault();
        await users.UpdateAsync(user);
    }

    // ---------- People page ----------

    public async Task<List<PersonAccount>> GetPeopleAsync(int groupId)
    {
        Dictionary<string, AppUser> accounts = await users.Users.ToDictionaryAsync(u => u.Id);
        List<Employee> everyone = await employees.GetEveryoneAsync(groupId);

        return everyone
            .Where(e => accounts.ContainsKey(e.UserId))
            .Select(e =>
            {
                AppUser user = accounts[e.UserId];
                return new PersonAccount(e, user.Id, user.Email ?? "", e.IsBoss, e.IsActive, user.MustChangePassword, e.RemovedOn);
            })
            .OrderBy(p => p.IsActive ? 0 : 1)
            .ThenBy(p => p.IsBoss ? 0 : 1)
            .ThenBy(p => p.Employee.Name)
            .ToList();
    }

    /// <summary>
    /// Adds someone to the group. A new account gets a temporary password to pass on (they pick their own when
    /// they first sign in). Adding a supervisor who already has an account just adds them to this group.
    /// </summary>
    public async Task<AddPersonResult> CreatePersonAsync(int groupId, string name, string email, bool isBoss)
    {
        name = name?.Trim() ?? "";
        email = email?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(name))
        {
            return new AddPersonResult(Result.Fail("Enter their name."), null, false);
        }
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            return new AddPersonResult(Result.Fail("Enter a valid email address."), null, false);
        }

        AppUser? existing = await users.FindByEmailAsync(email);
        if (existing != null)
        {
            List<Employee> memberships = await employees.GetMembershipsAsync(existing.Id);
            if (memberships.Any(m => m.GroupId == groupId && m.IsActive))
            {
                return new AddPersonResult(Result.Fail($"{existing.DisplayName} is already in this group."), null, false);
            }

            DateOnly today = DateOnly.FromDateTime(clock.Today);
            if (memberships.Any(m => m.IsActive))
            {
                // Their account is in use in another group. Supervisors can be in several groups (they keep their
                // password); employees only in one.
                bool existingIsSupervisor = await users.IsInRoleAsync(existing, Security.Roles.Boss);
                if (!isBoss || !existingIsSupervisor)
                {
                    return new AddPersonResult(Result.Fail("Someone already has an account with that email."), null, false);
                }

                await employees.ReturnAsync(groupId, existing.Id, existing.DisplayName, isBoss: true, today);
                return new AddPersonResult(Result.Ok(), null, true);
            }

            // Someone who was removed and isn't in any group now: start again with a clean slate,
            // as if their account was brand new (a new temporary password, which gets emailed again)
            (Result reset, string? newTemp) = await StartAccountAgainAsync(existing, name, isBoss, groupId);
            if (!reset.Success)
            {
                return new AddPersonResult(reset, null, false);
            }
            await employees.ReturnAsync(groupId, existing.Id, name, isBoss, today);
            return new AddPersonResult(Result.Ok(), newTemp, false, CameBack: true);
        }

        (Result result, AppUser? user, string? temp) = await CreateAccountAsync(name, email, isBoss, password: null);
        if (!result.Success)
        {
            return new AddPersonResult(result, null, false);
        }

        await employees.CreateAsync(groupId, user!.Id, name, isBoss);
        user.CurrentGroupId = groupId;
        await users.UpdateAsync(user);

        return new AddPersonResult(Result.Ok(), temp, false);
    }

    /// <summary>Changes someone's name, email or role.</summary>
    public async Task<Result> UpdatePersonAsync(int groupId, string userId, string name, string email, bool isBoss, string currentUserId)
    {
        name = name?.Trim() ?? "";
        email = email?.Trim() ?? "";

        AppUser? user = await users.FindByIdAsync(userId);
        Employee? employee = await employees.GetMembershipAsync(userId, groupId);
        if (user == null || employee == null)
        {
            return Result.Fail("That person could not be found.");
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            return Result.Fail("Enter their name.");
        }
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            return Result.Fail("Enter a valid email address.");
        }
        if (userId == currentUserId && !isBoss)
        {
            return Result.Fail("You can't remove your own supervisor role. Ask another supervisor to do it.");
        }

        bool roleChanged = employee.IsBoss != isBoss;
        if (roleChanged && !isBoss && (await employees.GetMembershipsAsync(userId)).Count(m => m.IsActive) > 1)
        {
            return Result.Fail("They supervise other groups too, so they can't become an employee. Remove them from the other groups first.");
        }

        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            AppUser? clash = await users.FindByEmailAsync(email);
            if (clash != null && clash.Id != user.Id)
            {
                return Result.Fail("Someone else already has an account with that email.");
            }
            user.Email = email;
            user.UserName = email;
        }

        user.DisplayName = name;
        IdentityResult updated = await users.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            return Result.Fail(Describe(updated));
        }
        await employees.RenameAsync(userId, name);

        if (roleChanged)
        {
            await users.RemoveFromRolesAsync(user, await users.GetRolesAsync(user));
            await users.AddToRoleAsync(user, isBoss ? Security.Roles.Boss : Security.Roles.Employee);
            // Their next page load picks up the new role
            await users.UpdateSecurityStampAsync(user);
            await employees.UpdateAsync(employee, isBoss, employee.IsActive);
        }

        return Result.Ok();
    }

    /// <summary>Gives someone in the group a new temporary password (they choose their own at next sign-in).</summary>
    public async Task<(Result Result, string? TempPassword)> ResetPasswordAsync(int groupId, string userId)
    {
        AppUser? user = await users.FindByIdAsync(userId);
        if (user == null || await employees.GetMembershipAsync(userId, groupId) == null)
        {
            return (Result.Fail("That person could not be found."), null);
        }

        string temp = GenerateTempPassword();
        string token = await users.GeneratePasswordResetTokenAsync(user);
        IdentityResult reset = await users.ResetPasswordAsync(user, token, temp);
        if (!reset.Succeeded)
        {
            return (Result.Fail(Describe(reset)), null);
        }

        user.MustChangePassword = true;
        await users.UpdateAsync(user);
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);

        return (Result.Ok(), temp);
    }

    /// <summary>
    /// Removes someone from the group (or brings them back). Their past hours stay in Reports.
    /// If they're not left in any group, their account can't sign in any more.
    /// </summary>
    public async Task<Result> SetActiveAsync(int groupId, string userId, bool active, string currentUserId)
    {
        if (userId == currentUserId && !active)
        {
            return Result.Fail("You can't remove yourself.");
        }

        AppUser? user = await users.FindByIdAsync(userId);
        Employee? employee = await employees.GetMembershipAsync(userId, groupId);
        if (user == null || employee == null)
        {
            return Result.Fail("That person could not be found.");
        }

        await employees.UpdateAsync(employee, employee.IsBoss, active);

        bool inAnyGroup = (await employees.GetMembershipsAsync(userId)).Any(m => m.IsActive);
        if (inAnyGroup)
        {
            await users.SetLockoutEndDateAsync(user, null);
            await users.ResetAccessFailedCountAsync(user);
        }
        else
        {
            await users.SetLockoutEnabledAsync(user, true);
            await users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        }

        // Signs them out of open pages so the change takes effect straight away
        await users.UpdateSecurityStampAsync(user);
        return Result.Ok();
    }

    /// <summary>
    /// Resets an account that isn't in any group any more so it's like new: new name and role, a new temporary
    /// password (returned), and no photo, colour or saved views. Lets them sign in again.
    /// </summary>
    private async Task<(Result Result, string? TempPassword)> StartAccountAgainAsync(AppUser user, string name, bool isBoss, int groupId)
    {
        string temp = GenerateTempPassword();
        string token = await users.GeneratePasswordResetTokenAsync(user);
        IdentityResult reset = await users.ResetPasswordAsync(user, token, temp);
        if (!reset.Succeeded)
        {
            return (Result.Fail(Describe(reset)), null);
        }

        user.DisplayName = name;
        user.MustChangePassword = true;
        user.CurrentGroupId = groupId;
        user.Photo = null;
        user.MyScheduleView = null;
        user.TeamView = null;
        IdentityResult updated = await users.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            return (Result.Fail(Describe(updated)), null);
        }

        await users.RemoveFromRolesAsync(user, await users.GetRolesAsync(user));
        await users.AddToRoleAsync(user, isBoss ? Security.Roles.Boss : Security.Roles.Employee);
        await employees.UpdateLookAsync(user.Id, color: null, photoVersion: null);

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        await users.UpdateSecurityStampAsync(user);
        return (Result.Ok(), temp);
    }

    // ---------- helpers ----------

    /// <summary>Creates a sign-in account. With no password, makes a temporary one (returned) that must be changed.</summary>
    public async Task<(Result Result, AppUser? User, string? TempPassword)> CreateAccountAsync(
        string name, string email, bool isBoss, string? password)
    {
        bool isTemporary = password == null;
        string chosen = password ?? GenerateTempPassword();

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = name,
            MustChangePassword = isTemporary
        };

        IdentityResult created = await users.CreateAsync(user, chosen);
        if (!created.Succeeded)
        {
            return (Result.Fail(Describe(created)), null, null);
        }

        await users.AddToRoleAsync(user, isBoss ? Security.Roles.Boss : Security.Roles.Employee);
        return (Result.Ok(), user, isTemporary ? chosen : null);
    }

    /// <summary>
    /// An easy-to-read temporary password like "kq7m-x3pa-zt9e": lowercase letters and digits
    /// (no look-alikes such as l/1 or o/0), always including a digit.
    /// </summary>
    public static string GenerateTempPassword()
    {
        const string all = "abcdefghjkmnpqrstuvwxyz23456789";

        string s;
        do
        {
            s = RandomNumberGenerator.GetString(all, 12);
        }
        // Password rules need at least one digit and one letter
        while (!s.Any(char.IsDigit) || !s.Any(char.IsLetter));

        return $"{s[..4]}-{s[4..8]}-{s[8..]}";
    }

    private static string Describe(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(e => e.Description));
}
