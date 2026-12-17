using Schedule.BlazorWebApp.Common;
using Schedule.BlazorWebApp.Components.Dialogs;
using Schedule.BlazorWebApp.Services;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;
using PersonDialogResult = Schedule.BlazorWebApp.Components.Dialogs.PersonDialog.PersonDialogResult;

namespace Schedule.BlazorWebApp.Components.Pages;

/// <summary>
/// Everyone sees who is in their group (and can add saved meeting locations). Supervisors also see the join code
/// and can rename or delete the group, add people, change roles, reset passwords and remove people.
/// </summary>
public partial class People : ComponentBase
{
    [Inject] private AccountService Accounts { get; set; } = default!;
    [Inject] private GroupService GroupService { get; set; } = default!;
    [Inject] private GroupContext Groups { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private AccountEmails Emails { get; set; } = default!;
    [Inject] private TeamService TeamService { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    [Inject] private IAuthorizationService AuthorizationService { get; set; } = default!;

    private Group? _group;
    private List<PersonAccount> _people = [];
    private List<PersonAccount> _archived = [];
    private bool _showArchive;
    private string _currentUserId = "";
    private bool _loading = true;
    private bool _isBoss;

    // Smaller teams inside the group, and which one the list is showing (null: everyone; 0: people with no team)
    private List<TeamService.TeamSummary> _teams = [];
    private int? _teamFilter;

    private TeamService.TeamSummary? TeamOf(PersonAccount p) =>
        p.Employee.TeamId is int id ? _teams.FirstOrDefault(t => t.Id == id) : null;

    private IEnumerable<PersonAccount> Shown => _teamFilter switch
    {
        null => _people,
        0 => _people.Where(p => TeamOf(p) == null),
        int id => _people.Where(p => p.Employee.TeamId == id)
    };

    /// <summary>Only supervisors can see the join code or change the group and who's in it.</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(_group))]
    private bool CanManage => _group != null && _isBoss;

    protected override async Task OnInitializedAsync()
    {
        System.Security.Claims.ClaimsPrincipal user = (await AuthState).User;
        _currentUserId = ClaimsHelper.UserId(user);
        _isBoss = (await AuthorizationService.AuthorizeAsync(user, Security.Policies.Boss)).Succeeded;
        _group = (await Groups.GetAsync())?.Group;
        _loading = false;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _loading = true;
        List<PersonAccount> everyone = _group == null ? [] : await Accounts.GetPeopleAsync(_group.Id);
        _people = everyone.Where(p => p.IsActive).ToList();
        _teams = _group == null ? [] : await TeamService.GetAsync(_group.Id);
        if (_teamFilter is int f && f != 0 && _teams.All(t => t.Id != f))
        {
            _teamFilter = null; // the team it was showing has gone
        }
        // People who were removed go in the archive (supervisors only), most recently removed first
        _archived = _isBoss
            ? everyone.Where(p => !p.IsActive).OrderByDescending(p => p.RemovedOn).ThenBy(p => p.Employee.Name).ToList()
            : [];
        _loading = false;
    }

    // ---------- the group (supervisors only) ----------

    private async Task CopyCodeAsync()
    {
        if (!CanManage)
        {
            return;
        }

        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", _group!.JoinCode);
            Snackbar.Add("Code copied", Severity.Success);
        }
        catch (JSException)
        {
            Snackbar.Add("Couldn't copy automatically. Select the code and copy it by hand.", Severity.Warning);
        }
    }

    private async Task NewCodeAsync()
    {
        bool? confirmed = await DialogService.ShowMessageBoxAsync(
            "Make a new code?",
            "The current code will stop working straight away. Anyone already in the group stays in it.",
            yesText: "Make new code", cancelText: "Cancel");
        if (confirmed != true || !CanManage)
        {
            return;
        }

        _group.JoinCode = await GroupService.RegenerateCodeAsync(_group.Id) ?? _group.JoinCode;
        Snackbar.Add("New code made. The old one no longer works.", Severity.Success);
    }

    private async Task RenameGroupAsync()
    {
        if (!CanManage)
        {
            return;
        }

        var parameters = new DialogParameters<TextPromptDialog>
        {
            { d => d.Title, "Rename group" },
            { d => d.Label, "Group name" },
            { d => d.Value, _group.Name },
            { d => d.ConfirmText, "Rename" }
        };
        IDialogReference dialog = await DialogService.ShowAsync<TextPromptDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.ExtraSmall, FullWidth = true });
        if (await dialog.Result is not { Canceled: false, Data: string name })
        {
            return;
        }

        Result result = await GroupService.RenameAsync(_group.Id, name);
        if (result.Success)
        {
            // Reload so the header shows the new name too
            Navigation.NavigateTo("people", forceLoad: true);
        }
        else
        {
            Snackbar.Add(result.Error, Severity.Error);
        }
    }

    private async Task LeaveGroupAsync()
    {
        if (!CanManage)
        {
            return;
        }

        bool? confirmed = await DialogService.ShowMessageBoxAsync(
            $"Leave {_group.Name}?",
            "You'll stop seeing this group. Another supervisor can add you back later.",
            yesText: "Leave group", cancelText: "Cancel");
        if (confirmed != true)
        {
            return;
        }

        Result result = await Accounts.LeaveGroupAsync(_group.Id, _currentUserId);
        if (!result.Success)
        {
            Snackbar.Add(result.Error, Severity.Warning);
            return;
        }
        Navigation.NavigateTo("", forceLoad: true);
    }

    private async Task DeleteGroupAsync()
    {
        if (!CanManage)
        {
            return;
        }

        var parameters = new DialogParameters<TextPromptDialog>
        {
            { d => d.Title, $"Delete {_group.Name}?" },
            { d => d.Message, "This permanently deletes the group and everything in it: everyone's hours, all meetings and reports, " +
                              "and the employees' accounts. Supervisors keep their accounts. This can't be undone. " +
                              $"To confirm, type the group's name: {_group.Name}" },
            { d => d.Label, "Group name" },
            { d => d.ConfirmText, "Delete forever" }
        };
        IDialogReference dialog = await DialogService.ShowAsync<TextPromptDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is not { Canceled: false, Data: string typed })
        {
            return;
        }

        Result result = await Accounts.DeleteGroupAsync(_group.Id, _currentUserId, typed);
        if (!result.Success)
        {
            Snackbar.Add(result.Error, Severity.Error);
            return;
        }
        Navigation.NavigateTo("", forceLoad: true);
    }

    // ---------- people (supervisors only) ----------

    private Task AddAsync() => AddPersonAsync(new DialogParameters<PersonDialog> { { d => d.IsNew, true } });

    /// <summary>
    /// Someone in the archive comes back. It's the same as adding them as new: a clean slate, with a new temporary
    /// password emailed to them (a supervisor still in other groups just keeps their password).
    /// </summary>
    private Task AddBackAsync(PersonAccount p) => AddPersonAsync(new DialogParameters<PersonDialog>
    {
        { d => d.IsNew, true },
        { d => d.IsComingBack, true },
        { d => d.Name, p.Employee.Name },
        { d => d.Email, p.Email },
        { d => d.IsBoss, p.IsBoss }
    });

    private async Task AddPersonAsync(DialogParameters<PersonDialog> parameters)
    {
        if (!CanManage)
        {
            return;
        }

        PersonDialogResult? input = await OpenPersonDialogAsync(parameters);
        if (input == null || !CanManage)
        {
            return;
        }

        AddPersonResult added = await Accounts.CreatePersonAsync(_group.Id, input.Name, input.Email, input.IsBoss);
        if (!added.Result.Success)
        {
            Snackbar.Add(added.Result.Error, Severity.Error);
            return;
        }

        await LoadAsync();
        StateHasChanged(); // show the updated list behind the pop-up

        // Email them the site's address (and, for a new account, their temporary password)
        string siteUrl = Navigation.BaseUri;
        if (added.AddedExistingSupervisor)
        {
            bool emailed = await Emails.SendAddedToGroupAsync(input.Name, input.Email, _group.Name, siteUrl);
            Snackbar.Add($"{input.Email} already had a supervisor account, so they've been added to {_group.Name}. They use their usual password." +
                         (emailed ? " We've emailed them to let them know." : ""), Severity.Success);
        }
        else
        {
            bool emailed = await Emails.SendNewAccountAsync(input.Name, input.Email, _group.Name, added.TempPassword!, siteUrl);
            await ShowPasswordAsync(added.CameBack ? $"{input.Name} added back" : "Account created",
                input.Name, input.Email, added.TempPassword!, emailed);
        }
    }

    private async Task EditAsync(PersonAccount p)
    {
        PersonDialogResult? input = await OpenPersonDialogAsync(new DialogParameters<PersonDialog>
        {
            { d => d.IsNew, false },
            { d => d.Name, p.Employee.Name },
            { d => d.Email, p.Email },
            { d => d.IsBoss, p.IsBoss }
        });
        if (input == null || !CanManage)
        {
            return;
        }

        Result result = await Accounts.UpdatePersonAsync(_group.Id, p.UserId, input.Name, input.Email, input.IsBoss, _currentUserId);
        Snackbar.Add(result.Success ? $"{input.Name} updated" : result.Error, result.Success ? Severity.Success : Severity.Error);
        await LoadAsync();
    }

    private async Task ResetPasswordAsync(PersonAccount p)
    {
        bool? confirmed = await DialogService.ShowMessageBoxAsync(
            "Reset password?",
            $"{p.Employee.Name} will get a new temporary password and their old one will stop working.",
            yesText: "Reset password", cancelText: "Cancel");
        if (confirmed != true || !CanManage)
        {
            return;
        }

        var (result, tempPassword) = await Accounts.ResetPasswordAsync(_group.Id, p.UserId);
        if (!result.Success)
        {
            Snackbar.Add(result.Error, Severity.Error);
            return;
        }

        await LoadAsync();
        await ShowPasswordAsync("Password reset", p.Employee.Name, p.Email, tempPassword!);
    }

    private async Task RemoveAsync(PersonAccount p)
    {
        if (!CanManage)
        {
            return;
        }

        string detail = p.IsBoss
            ? "They'll no longer see this group. If it's their only group, they won't be able to sign in."
            : "They won't be able to sign in and will be taken off the team calendar. Their past hours stay in Reports.";
        bool? confirmed = await DialogService.ShowMessageBoxAsync(
            $"Remove {p.Employee.Name} from {_group.Name}?",
            detail + " They'll move to the archive at the bottom of this page, where you can add them back later.",
            yesText: "Remove", cancelText: "Cancel");
        if (confirmed != true || !CanManage)
        {
            return;
        }

        Result result = await Accounts.SetActiveAsync(_group.Id, p.UserId, false, _currentUserId);
        Snackbar.Add(result.Success ? $"{p.Employee.Name} removed and moved to the archive" : result.Error,
            result.Success ? Severity.Success : Severity.Error);
        await LoadAsync();
    }

    // ---------- teams (supervisors only) ----------

    /// <summary>Makes a new team; from a person's team menu, it puts them in it too.</summary>
    private async Task NewTeamAsync() => await NewTeamAsync(null);

    private async Task NewTeamAsync(PersonAccount? forPerson)
    {
        if (!CanManage)
        {
            return;
        }
        string color = TeamService.Colors[_teams.Count % TeamService.Colors.Count];
        ProjectDialog.ProjectDialogResult? input = await OpenTeamDialogAsync("", color, isNew: true);
        if (input == null || !CanManage)
        {
            return;
        }

        var (result, teamId) = await TeamService.AddAsync(_group.Id, input.Name, input.Color);
        if (!result.Success)
        {
            Snackbar.Add(result.Error, Severity.Error);
            return;
        }
        if (forPerson != null)
        {
            await TeamService.AssignAsync(_group.Id, forPerson.Employee.Id, teamId);
            forPerson.Employee.TeamId = teamId;
        }
        Snackbar.Add(forPerson == null ? $"{input.Name} team made" : $"{input.Name} team made, with {forPerson.Employee.Name} in it", Severity.Success);
        await LoadAsync();
    }

    private async Task EditTeamAsync(TeamService.TeamSummary team)
    {
        ProjectDialog.ProjectDialogResult? input = await OpenTeamDialogAsync(team.Name, team.Color, isNew: false);
        if (input == null || !CanManage)
        {
            return;
        }

        Result result = await TeamService.UpdateAsync(_group.Id, team.Id, input.Name, input.Color);
        Snackbar.Add(result.Success ? "Team saved" : result.Error, result.Success ? Severity.Success : Severity.Error);
        await LoadAsync();
    }

    private async Task DeleteTeamAsync(TeamService.TeamSummary team)
    {
        string who = team.Members switch
        {
            0 => "Nobody is in it.",
            1 => "The 1 person in it stays in the group, just without a team.",
            int n => $"The {n} people in it stay in the group, just without a team."
        };
        bool? confirmed = await DialogService.ShowMessageBoxAsync($"Delete the {team.Name} team?", who,
            yesText: "Delete team", cancelText: "Cancel");
        if (confirmed != true || !CanManage)
        {
            return;
        }

        Result result = await TeamService.DeleteAsync(_group.Id, team.Id);
        Snackbar.Add(result.Success ? $"{team.Name} team deleted" : result.Error, result.Success ? Severity.Success : Severity.Error);
        await LoadAsync();
    }

    private async Task AssignAsync(PersonAccount p, int? teamId)
    {
        if (!CanManage)
        {
            return;
        }

        Result result = await TeamService.AssignAsync(_group.Id, p.Employee.Id, teamId);
        if (!result.Success)
        {
            Snackbar.Add(result.Error, Severity.Error);
        }
        await LoadAsync();
    }

    private async Task<ProjectDialog.ProjectDialogResult?> OpenTeamDialogAsync(string name, string color, bool isNew)
    {
        var parameters = new DialogParameters<ProjectDialog>
        {
            { d => d.Noun, "team" },
            { d => d.Intro, "A smaller team inside the group. Put people in it from the Team column in the list of people." },
            { d => d.Placeholder, "Night crew" },
            { d => d.MaxName, TeamService.MaxName },
            { d => d.Name, name },
            { d => d.ProjectColor, color },
            { d => d.IsNew, isNew }
        };
        IDialogReference dialog = await DialogService.ShowAsync<ProjectDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
        DialogResult? result = await dialog.Result;
        return result is { Canceled: false, Data: ProjectDialog.ProjectDialogResult r } ? r : null;
    }

    private async Task<PersonDialogResult?> OpenPersonDialogAsync(DialogParameters<PersonDialog> parameters)
    {
        IDialogReference dialog = await DialogService.ShowAsync<PersonDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
        DialogResult? result = await dialog.Result;
        return result is { Canceled: false, Data: PersonDialogResult r } ? r : null;
    }

    private async Task ShowPasswordAsync(string heading, string name, string email, string password, bool? emailed = null)
    {
        var parameters = new DialogParameters<TempPasswordDialog>
        {
            { d => d.Heading, heading },
            { d => d.Name, name },
            { d => d.Email, email },
            { d => d.Password, password },
            { d => d.Emailed, emailed }
        };
        IDialogReference dialog = await DialogService.ShowAsync<TempPasswordDialog>(null, parameters,
            new DialogOptions { MaxWidth = MaxWidth.Small, BackdropClick = false });
        await dialog.Result;
    }
}
