using Schedule.BlazorWebApp.Services;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Services;
using MudBlazor;

namespace Schedule.BlazorWebApp.Components.Dialogs;

/// <summary>
/// Making, changing and deleting Tasks projects, from the board's project stacks or the Projects list. Every change
/// tells other open pages showing the board to update. Each method returns true if something changed.
/// </summary>
public sealed class ProjectActions(IDialogService dialogs, TaskService tasks, ISnackbar snackbar, TaskBoardNotifier notifier, IClock clock)
{
    public int GroupId { get; set; }
    public bool IsBoss { get; set; }
    public string MyUserId { get; set; } = "";
    public string MyName { get; set; } = "";

    private TaskActor Actor => new(MyUserId, MyName, IsBoss, clock.Now);

    /// <summary>Whoever made a project, or a supervisor, can change or delete it.</summary>
    public bool CanManage(TaskProject project) => IsBoss || project.CreatedById == MyUserId;

    public async Task<bool> CreateAsync()
    {
        IDialogReference dialog = await dialogs.ShowAsync<ProjectDialog>(null, new DialogParameters<ProjectDialog>(),
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
        if (await dialog.Result is not { Canceled: false, Data: ProjectDialog.ProjectDialogResult made })
        {
            return false;
        }
        var (result, _) = await tasks.CreateProjectAsync(GroupId, made.Name, made.Color);
        return Done(result, $"Project \"{made.Name}\" made. Add cards to it from a card's Project picker.");
    }

    public async Task<bool> EditAsync(TaskProject project)
    {
        var parameters = new DialogParameters<ProjectDialog>
        {
            { d => d.Name, project.Name },
            { d => d.ProjectColor, project.Color },
            { d => d.IsNew, false }
        };
        IDialogReference dialog = await dialogs.ShowAsync<ProjectDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
        return await dialog.Result is { Canceled: false, Data: ProjectDialog.ProjectDialogResult changed } &&
               Done(await tasks.UpdateProjectAsync(GroupId, project.Id, changed.Name, changed.Color, Actor), "Project saved");
    }

    /// <summary>Asks whether to keep the project's cards or delete them too, then deletes.</summary>
    public async Task<bool> DeleteAsync(ProjectSummary project)
    {
        IDialogReference dialog = await dialogs.ShowAsync<DeleteProjectDialog>(null,
            new DialogParameters<DeleteProjectDialog> { { d => d.Project, project } },
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
        if (await dialog.Result is not { Canceled: false, Data: bool deleteCards })
        {
            return false;
        }
        return Done(await tasks.DeleteProjectAsync(GroupId, project.Project.Id, Actor, deleteCards),
            deleteCards ? "Project and its cards deleted" : "Project deleted. Its cards are still on the board.");
    }

    private bool Done(Result result, string success)
    {
        snackbar.Add(result.Success ? success : result.Error, result.Success ? Severity.Success : Severity.Warning);
        if (result.Success)
        {
            notifier.NotifyChanged(GroupId);
        }
        return result.Success;
    }
}
