using System.Security.Cryptography;
using Schedule.BlazorWebApp.Common;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Schedule.BlazorWebApp.Services;

/// <summary>One row on the People page: the person plus their sign-in account.</summary>
public record PersonAccount(
    Employee Employee,
    string UserId,
    string Email,
    bool IsBoss,
    bool IsActive,
    bool MustChangePassword);

/// <summary>
/// Everything to do with sign-in accounts: adding people, roles, password resets and disabling accounts.
/// Each account has a matching <see cref="Employee"/> row that holds their schedule.
/// </summary>
public class AccountService(
    UserManager<AppUser> users,
    RoleManager<IdentityRole> roles,
    EmployeeService employees)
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

    /// <summary>False until the very first account has been created (see the Setup page).</summary>
    public Task<bool> AnyAccountsAsync() => users.Users.AnyAsync();

    public async Task<List<PersonAccount>> GetPeopleAsync()
    {
        Dictionary<string, AppUser> accounts = await users.Users.ToDictionaryAsync(u => u.Id);
        List<Employee> everyone = await employees.GetEveryoneAsync();

        return everyone
            .Where(e => accounts.ContainsKey(e.UserId))
            .Select(e =>
            {
                AppUser user = accounts[e.UserId];
                return new PersonAccount(e, user.Id, user.Email ?? "", e.IsBoss, e.IsActive, user.MustChangePassword);
            })
            .OrderBy(p => p.IsActive ? 0 : 1)
            .ThenBy(p => p.IsBoss ? 0 : 1)
            .ThenBy(p => p.Employee.Name)
            .ToList();
    }

    /// <summary>
    /// Adds a person with a sign-in account. If no <paramref name="password"/> is given, a temporary one is
    /// made up and returned so the boss can pass it on; the person then picks their own when they first sign in.
    /// </summary>
    public async Task<(Result Result, string? TempPassword)> CreatePersonAsync(
        string name, string email, bool isBoss, string? password = null)
    {
        name = name?.Trim() ?? "";
        email = email?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(name))
        {
            return (Result.Fail("Enter their name."), null);
        }
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            return (Result.Fail("Enter a valid email address."), null);
        }
        if (await users.FindByEmailAsync(email) != null)
        {
            return (Result.Fail("Someone already has an account with that email."), null);
        }

        bool isTemporary = password == null;
        string chosenPassword = password ?? GenerateTempPassword();

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = name,
            MustChangePassword = isTemporary
        };

        IdentityResult created = await users.CreateAsync(user, chosenPassword);
        if (!created.Succeeded)
        {
            return (Result.Fail(Describe(created)), null);
        }

        await users.AddToRoleAsync(user, isBoss ? Security.Roles.Boss : Security.Roles.Employee);
        await employees.CreateAsync(user.Id, name, isBoss);

        return (Result.Ok(), isTemporary ? chosenPassword : null);
    }

    /// <summary>Changes someone's name, email or role.</summary>
    public async Task<Result> UpdatePersonAsync(string userId, string name, string email, bool isBoss, string currentUserId)
    {
        name = name?.Trim() ?? "";
        email = email?.Trim() ?? "";

        AppUser? user = await users.FindByIdAsync(userId);
        Employee? employee = await employees.GetByUserIdAsync(userId);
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
            return Result.Fail("You can't remove your own boss role. Ask another boss to do it.");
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

        bool roleChanged = employee.IsBoss != isBoss;
        if (roleChanged)
        {
            await users.RemoveFromRolesAsync(user, Security.Roles.All);
            await users.AddToRoleAsync(user, isBoss ? Security.Roles.Boss : Security.Roles.Employee);
            // Their next page load picks up the new role (they're asked to sign in again)
            await users.UpdateSecurityStampAsync(user);
        }

        await employees.UpdateAsync(employee, name, isBoss, employee.IsActive);
        return Result.Ok();
    }

    /// <summary>Gives the person a new temporary password (they choose their own at next sign-in).</summary>
    public async Task<(Result Result, string? TempPassword)> ResetPasswordAsync(string userId)
    {
        AppUser? user = await users.FindByIdAsync(userId);
        if (user == null)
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
    /// Disables (they can't sign in, and are taken off the team) or re-enables someone.
    /// Their past hours are kept for reports.
    /// </summary>
    public async Task<Result> SetActiveAsync(string userId, bool active, string currentUserId)
    {
        if (userId == currentUserId && !active)
        {
            return Result.Fail("You can't disable your own account.");
        }

        AppUser? user = await users.FindByIdAsync(userId);
        Employee? employee = await employees.GetByUserIdAsync(userId);
        if (user == null || employee == null)
        {
            return Result.Fail("That person could not be found.");
        }

        if (active)
        {
            await users.SetLockoutEndDateAsync(user, null);
            await users.ResetAccessFailedCountAsync(user);
        }
        else
        {
            await users.SetLockoutEnabledAsync(user, true);
            await users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
            // Signs them out of any open pages
            await users.UpdateSecurityStampAsync(user);
        }

        await employees.UpdateAsync(employee, employee.Name, employee.IsBoss, active);
        return Result.Ok();
    }

    /// <summary>
    /// An easy-to-read temporary password like "kq7m-x3pa-zt9e": lowercase letters and digits
    /// (no look-alikes such as l/1 or o/0), always including a digit.
    /// </summary>
    public static string GenerateTempPassword()
    {
        const string letters = "abcdefghjkmnpqrstuvwxyz";
        const string digits = "23456789";
        const string all = letters + digits;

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
