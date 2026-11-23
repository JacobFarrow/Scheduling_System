using Schedule.BlazorWebApp.Common;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Schedule.Infrastructure.Identity;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;

namespace Schedule.BlazorWebApp.Services;

/// <summary>The signed-in person's own profile, as shown on the Profile page and in the header.</summary>
public record MyProfile(
    string Name,
    string Email,
    string? Color,
    string? PhotoVersion,
    Employee? Me,
    string? MyScheduleView,
    string? TeamView,
    int? BirthMonth,
    int? BirthDay,
    string? Theme,
    bool HideWhosIn);

/// <summary>
/// Lets each person change their own name, email, colour, photo and how their pages open.
/// Only ever changes the signed-in person's own account.
/// </summary>
public class ProfileService(
    AuthenticationStateProvider authStateProvider,
    UserManager<AppUser> users,
    EmployeeService employees,
    GroupContext groups)
{
    /// <summary>The views each page can open in (null means automatic: list on phones, the first one otherwise).</summary>
    public static readonly string[] MyScheduleViews = ["Calendar", "List"];
    public static readonly string[] TeamViews = ["Calendar", "Roster", "List"];

    /// <summary>Raised after any change, so the header can update straight away.</summary>
    public event Action? Changed;

    /// <summary>Photos are resized in the browser first, so anything bigger than this isn't one of ours.</summary>
    public const int MaxPhotoBytes = 512 * 1024;

    public async Task<MyProfile?> GetAsync()
    {
        // Remembered for the tab by GroupContext (loaded once, so the header and page don't both hit the database)
        AppUser? user = await groups.GetUserAsync();
        if (user == null)
        {
            return null;
        }

        // Colour and photo are kept the same on all of someone's groups, so any of their rows will do
        Employee? me = (await groups.GetAsync())?.Me;
        Employee? any = me ?? (await employees.GetMembershipsAsync(user.Id)).FirstOrDefault();

        return new MyProfile(user.DisplayName, user.Email ?? "", any?.Color, any?.PhotoVersion, me,
            user.MyScheduleView, user.TeamView, any?.BirthMonth, any?.BirthDay, user.Theme, user.HideWhosIn);
    }

    /// <summary>Changes their name and email. Changing the email (what they sign in with) needs their password.</summary>
    public async Task<Result> SaveDetailsAsync(string name, string email, string? currentPassword)
    {
        AppUser? user = await CurrentUserAsync();
        if (user == null)
        {
            return Result.Fail("Please sign in again.");
        }

        name = name?.Trim() ?? "";
        email = email?.Trim() ?? "";
        if (name.Length == 0)
        {
            return Result.Fail("Enter your name.");
        }
        if (email.Length == 0 || !email.Contains('@'))
        {
            return Result.Fail("Enter a valid email address.");
        }

        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(currentPassword) || !await users.CheckPasswordAsync(user, currentPassword))
            {
                return Result.Fail("To change your email, enter your current password.");
            }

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
            return Result.Fail(string.Join(" ", updated.Errors.Select(e => e.Description)));
        }

        await employees.RenameAsync(user.Id, name);
        groups.Reload();
        Changed?.Invoke();
        return Result.Ok();
    }

    /// <summary>Picks a colour from <see cref="PersonStyle.Palette"/>, or null to go back to automatic.</summary>
    public async Task<Result> SetColorAsync(string? color)
    {
        if (color != null && !PersonStyle.IsValidColor(color))
        {
            return Result.Fail("Pick one of the colours shown.");
        }

        MyProfile? profile = await GetAsync();
        AppUser? user = await CurrentUserAsync();
        if (profile == null || user == null)
        {
            return Result.Fail("Please sign in again.");
        }

        await employees.UpdateLookAsync(user.Id, color, profile.PhotoVersion);
        groups.Reload();
        Changed?.Invoke();
        return Result.Ok();
    }

    /// <summary>Saves a new profile photo (a JPEG that the browser has already shrunk).</summary>
    public async Task<Result> SetPhotoAsync(byte[] jpeg)
    {
        // Only accept real JPEG data (it always starts with FF D8 FF), so nothing else can be served as a photo
        if (jpeg.Length < 4 || jpeg.Length > MaxPhotoBytes || jpeg[0] != 0xFF || jpeg[1] != 0xD8 || jpeg[2] != 0xFF)
        {
            return Result.Fail("That photo couldn't be used. Try a JPG or PNG picture.");
        }

        AppUser? user = await CurrentUserAsync();
        MyProfile? profile = await GetAsync();
        if (user == null || profile == null)
        {
            return Result.Fail("Please sign in again.");
        }

        user.Photo = jpeg;
        await users.UpdateAsync(user);
        await employees.UpdateLookAsync(user.Id, profile.Color, Guid.NewGuid().ToString("N")[..12]);
        groups.Reload();
        Changed?.Invoke();
        return Result.Ok();
    }

    public async Task<Result> RemovePhotoAsync()
    {
        AppUser? user = await CurrentUserAsync();
        MyProfile? profile = await GetAsync();
        if (user == null || profile == null)
        {
            return Result.Fail("Please sign in again.");
        }

        user.Photo = null;
        await users.UpdateAsync(user);
        await employees.UpdateLookAsync(user.Id, profile.Color, null);
        groups.Reload();
        Changed?.Invoke();
        return Result.Ok();
    }

    /// <summary>How My Schedule and Team open for them (null = automatic).</summary>
    public async Task<Result> SetDefaultViewsAsync(string? mySchedule, string? team)
    {
        if ((mySchedule != null && !MyScheduleViews.Contains(mySchedule)) || (team != null && !TeamViews.Contains(team)))
        {
            return Result.Fail("Pick one of the options shown.");
        }

        AppUser? user = await CurrentUserAsync();
        if (user == null)
        {
            return Result.Fail("Please sign in again.");
        }

        user.MyScheduleView = mySchedule;
        user.TeamView = team;
        await users.UpdateAsync(user);
        return Result.Ok();
    }

    /// <summary>Light, dark, or null to match their device.</summary>
    public static readonly string[] Themes = ["Light", "Dark"];

    /// <summary>Their birthday (month and day; null to remove it). It shows on everyone's calendars.</summary>
    public async Task<Result> SetBirthdayAsync(int? month, int? day)
    {
        AppUser? user = await CurrentUserAsync();
        if (user == null)
        {
            return Result.Fail("Please sign in again.");
        }

        Result result = await employees.SetBirthdayAsync(user.Id, month, day);
        if (result.Success)
        {
            groups.Reload();
            Changed?.Invoke();
        }
        return result;
    }

    /// <summary>Light or dark (null = match their device). The header switches straight away.</summary>
    public async Task<Result> SetThemeAsync(string? theme)
    {
        if (theme != null && !Themes.Contains(theme))
        {
            return Result.Fail("Pick one of the options shown.");
        }

        AppUser? user = await CurrentUserAsync();
        if (user == null)
        {
            return Result.Fail("Please sign in again.");
        }

        user.Theme = theme;
        await users.UpdateAsync(user);
        groups.Reload();
        Changed?.Invoke();
        return Result.Ok();
    }

    /// <summary>Shows or hides the "who's in today" bubble in the corner of every page.</summary>
    public async Task<Result> SetHideWhosInAsync(bool hide)
    {
        AppUser? user = await CurrentUserAsync();
        if (user == null)
        {
            return Result.Fail("Please sign in again.");
        }

        user.HideWhosIn = hide;
        await users.UpdateAsync(user);
        Changed?.Invoke();
        return Result.Ok();
    }

    private async Task<AppUser?> CurrentUserAsync()
    {
        string userId = ClaimsHelper.UserId((await authStateProvider.GetAuthenticationStateAsync()).User);
        return string.IsNullOrEmpty(userId) ? null : await users.FindByIdAsync(userId);
    }
}
