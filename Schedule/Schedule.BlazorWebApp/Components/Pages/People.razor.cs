using Schedule.BlazorWebApp.Common;
using Schedule.BlazorWebApp.Components.Dialogs;
using Schedule.BlazorWebApp.Services;
using Schedule.Core.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;
using PersonDialogResult = Schedule.BlazorWebApp.Components.Dialogs.PersonDialog.PersonDialogResult;

namespace Schedule.BlazorWebApp.Components.Pages;

/// <summary>Bosses: add people, change roles, reset passwords, disable accounts.</summary>
public partial class People : ComponentBase
{
    [Inject] private AccountService Accounts { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    private List<PersonAccount> _people = [];
    private string _currentUserId = "";
    private bool _loading = true;

    protected override async Task OnInitializedAsync()
    {
        _currentUserId = ClaimsHelper.UserId((await AuthState).User);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _loading = true;
        _people = await Accounts.GetPeopleAsync();
        _loading = false;
    }

    private async Task AddAsync()
    {
        PersonDialogResult? input = await OpenPersonDialogAsync(new DialogParameters<PersonDialog> { { d => d.IsNew, true } });
        if (input == null)
        {
            return;
        }

        var (result, tempPassword) = await Accounts.CreatePersonAsync(input.Name, input.Email, input.IsBoss);
        if (!result.Success)
        {
            Snackbar.Add(result.Error, Severity.Error);
            return;
        }

        await LoadAsync();
        await ShowPasswordAsync("Account created", input.Name, input.Email, tempPassword!);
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
        if (input == null)
        {
            return;
        }

        Result result = await Accounts.UpdatePersonAsync(p.UserId, input.Name, input.Email, input.IsBoss, _currentUserId);
        Snackbar.Add(result.Success ? $"{input.Name} updated" : result.Error, result.Success ? Severity.Success : Severity.Error);
        await LoadAsync();
    }

    private async Task ResetPasswordAsync(PersonAccount p)
    {
        bool? confirmed = await DialogService.ShowMessageBoxAsync(
            "Reset password?",
            $"{p.Employee.Name} will get a new temporary password and their old one will stop working.",
            yesText: "Reset password", cancelText: "Cancel");
        if (confirmed != true)
        {
            return;
        }

        var (result, tempPassword) = await Accounts.ResetPasswordAsync(p.UserId);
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
        if (!active)
        {
            bool? confirmed = await DialogService.ShowMessageBoxAsync(
                $"Disable {p.Employee.Name}?",
                "They won't be able to sign in and will be taken off the team calendar. Their past hours stay in Reports, and you can re-enable them later.",
                yesText: "Disable", cancelText: "Cancel");
            if (confirmed != true)
            {
                return;
            }
        }

        Result result = await Accounts.SetActiveAsync(p.UserId, active, _currentUserId);
        Snackbar.Add(result.Success ? (active ? $"{p.Employee.Name} re-enabled" : $"{p.Employee.Name} disabled") : result.Error,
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
