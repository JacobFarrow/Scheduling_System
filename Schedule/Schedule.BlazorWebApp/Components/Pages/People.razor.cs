using Schedule.BlazorWebApp.Common;
using Schedule.BlazorWebApp.Components.Dialogs;
using Schedule.BlazorWebApp.Services;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;
using PersonDialogResult = Schedule.BlazorWebApp.Components.Dialogs.PersonDialog.PersonDialogResult;

namespace Schedule.BlazorWebApp.Components.Pages;

/// <summary>
/// Supervisors: the group's code and name, and its people: add, change roles, reset passwords, remove.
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

    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    private Group? _group;
    private List<PersonAccount> _people = [];
    private string _currentUserId = "";
    private bool _loading = true;

    protected override async Task OnInitializedAsync()
    {
        _currentUserId = ClaimsHelper.UserId((await AuthState).User);
        _group = (await Groups.GetAsync())?.Group;
        _loading = false;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _loading = true;
        _people = _group == null ? [] : await Accounts.GetPeopleAsync(_group.Id);
        _loading = false;
    }

    // ---------- the group ----------

    private async Task CopyCodeAsync()
    {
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
        if (confirmed != true || _group == null)
        {
            return;
        }

        _group.JoinCode = await GroupService.RegenerateCodeAsync(_group.Id) ?? _group.JoinCode;
        Snackbar.Add("New code made. The old one no longer works.", Severity.Success);
    }

    private async Task RenameGroupAsync()
    {
        if (_group == null)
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
        if (_group == null)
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
        if (_group == null)
        {
            return;
        }

        var parameters = new DialogParameters<TextPromptDialog>
        {
            { d => d.Title, $"Delete {_group.Name}?" },
            { d => d.Message, "This permanently deletes the group and everything in it: everyone's hours, all meetings and reports, " +
                              "and the coworkers' accounts. Supervisors keep their accounts. This can't be undone. " +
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

    // ---------- people ----------

    private async Task AddAsync()
    {
        if (_group == null)
        {
            return;
        }

        PersonDialogResult? input = await OpenPersonDialogAsync(new DialogParameters<PersonDialog> { { d => d.IsNew, true } });
        if (input == null)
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
        if (added.AddedExistingSupervisor)
        {
            Snackbar.Add($"{input.Email} already had a supervisor account, so they've been added to {_group.Name}. They use their usual password.", Severity.Success);
        }
        else
        {
            await ShowPasswordAsync("Account created", input.Name, input.Email, added.TempPassword!);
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
        if (input == null || _group == null)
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
        if (confirmed != true || _group == null)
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

    private async Task SetActiveAsync(PersonAccount p, bool active)
    {
        if (_group == null)
        {
            return;
        }

        if (!active)
        {
            string detail = p.IsBoss
                ? "They'll no longer see this group. If it's their only group, they won't be able to sign in."
                : "They won't be able to sign in and will be taken off the team calendar. Their past hours stay in Reports.";
            bool? confirmed = await DialogService.ShowMessageBoxAsync(
                $"Remove {p.Employee.Name} from {_group.Name}?",
                detail + " You can add them back later.",
                yesText: "Remove", cancelText: "Cancel");
            if (confirmed != true)
            {
                return;
            }
        }

        Result result = await Accounts.SetActiveAsync(_group.Id, p.UserId, active, _currentUserId);
        Snackbar.Add(result.Success ? (active ? $"{p.Employee.Name} added back" : $"{p.Employee.Name} removed") : result.Error,
            result.Success ? Severity.Success : Severity.Error);
        await LoadAsync();
    }

    private async Task<PersonDialogResult?> OpenPersonDialogAsync(DialogParameters<PersonDialog> parameters)
    {
        IDialogReference dialog = await DialogService.ShowAsync<PersonDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
        DialogResult? result = await dialog.Result;
        return result is { Canceled: false, Data: PersonDialogResult r } ? r : null;
    }

    private async Task ShowPasswordAsync(string heading, string name, string email, string password)
    {
        var parameters = new DialogParameters<TempPasswordDialog>
        {
            { d => d.Heading, heading },
            { d => d.Name, name },
            { d => d.Email, email },
            { d => d.Password, password }
        };
        IDialogReference dialog = await DialogService.ShowAsync<TempPasswordDialog>(null, parameters,
            new DialogOptions { MaxWidth = MaxWidth.Small, BackdropClick = false });
        await dialog.Result;
    }
}
