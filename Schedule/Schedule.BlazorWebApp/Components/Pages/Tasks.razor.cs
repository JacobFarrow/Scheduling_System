using Microsoft.JSInterop;
using System.Security.Claims;
using Schedule.BlazorWebApp.Common;
using Schedule.BlazorWebApp.Components.Dialogs;
using Schedule.BlazorWebApp.Services;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;
using TaskDialogAction = Schedule.BlazorWebApp.Components.Dialogs.TaskCardDialog.TaskDialogAction;
using TaskDialogResult = Schedule.BlazorWebApp.Components.Dialogs.TaskCardDialog.TaskDialogResult;

namespace Schedule.BlazorWebApp.Components.Pages;

/// <summary>
/// The group's Tasks board: Backlog, This sprint, Work in progress and Review. Drag cards between columns;
/// a supervisor approves each card's story before it leaves the Backlog, and approves finished work out of Review
/// (it then goes to the archive). Everyone looking at the board sees changes straight away.
/// </summary>
public partial class Tasks : ComponentBase, IDisposable
{
    [Inject] private TaskService TaskService { get; set; } = default!;
    [Inject] private EmployeeService EmployeeService { get; set; } = default!;
    [Inject] private GroupContext Groups { get; set; } = default!;
    [Inject] private TaskBoardNotifier Notifier { get; set; } = default!;
    [Inject] private IAuthorizationService AuthorizationService { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IClock Clock { get; set; } = default!;
    [Inject] private Microsoft.JSInterop.IJSRuntime JS { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    private int _groupId;
    private Employee? _me;
    private bool _isBoss;
    private string _myUserId = "";
    private string _myName = "";
    private bool _loading = true;

    private List<TaskCard> _cards = [];
    private List<Employee> _people = [];
    private TaskCardActions _actions = default!;

    // Board or archive, and "just my cards"
    private bool _showArchive;
    private bool _onlyMine;
    private string _search = "";
    private List<TaskCard> _archive = [];

    // On phones, one column at a time
    private TaskColumn _phoneColumn = TaskColumn.ThisSprint;

    // Dragging
    private TaskCard? _dragging;
    private TaskColumn? _dragOver;

    private DateOnly _today;

    /// <summary>A card to open straight away (from a notification: tasks?card=12).</summary>
    [SupplyParameterFromQuery(Name = "card")] public int? CardId { get; set; }

    /// <summary>Which part of the card to show first (tasks?card=12&amp;tab=comments).</summary>
    [SupplyParameterFromQuery(Name = "tab")] public string? Tab { get; set; }

    private int? _openCard;

    protected override void OnParametersSet() => _openCard = CardId;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await LoadOpenProjectsAsync();
        }
        if (_openCard is int id && !_loading && _groupId != 0)
        {
            _openCard = null;
            TaskCard? card = _cards.FirstOrDefault(c => c.Id == id) ?? await TaskService.GetAsync(_groupId, id);
            if (card != null)
            {
                await OpenAsync(card, Tab);
            }
            else
            {
                Snackbar.Add("That card could not be found. It may have been deleted.", Severity.Info);
            }
        }
    }

    protected override async Task OnInitializedAsync()
    {
        ClaimsPrincipal user = (await AuthState).User;
        _isBoss = (await AuthorizationService.AuthorizeAsync(user, Security.Policies.Boss)).Succeeded;
        _myUserId = ClaimsHelper.UserId(user);
        _myName = ClaimsHelper.DisplayName(user);
        _today = DateOnly.FromDateTime(Clock.Today);

        CurrentGroup? current = await Groups.GetAsync();
        if (current != null)
        {
            _groupId = current.Group.Id;
            _me = current.Me;
            _people = (await EmployeeService.GetTeamAsync(_groupId))
                .OrderBy(p => p.Id == _me?.Id ? 0 : 1).ThenBy(p => p.Name).ToList();
            _actions = new TaskCardActions(DialogService, TaskService, Snackbar, Notifier, Clock)
            {
                GroupId = _groupId, People = _people, IsBoss = _isBoss, Me = _me, MyUserId = _myUserId, MyName = _myName
            };
            Notifier.Changed += OnBoardChanged;
            await LoadAsync();
        }
        _loading = false;
    }

    private async Task LoadAsync()
    {
        _cards = await TaskService.GetBoardAsync(_groupId);
        _projects = await TaskService.GetProjectsAsync(_groupId);
        if (_showArchive)
        {
            _archive = await TaskService.GetArchiveAsync(_groupId, _search);
        }
    }

    /// <summary>Someone else changed the board: show it straight away.</summary>
    private void OnBoardChanged(int groupId)
    {
        if (groupId != _groupId)
        {
            return;
        }
        _ = InvokeAsync(async () =>
        {
            await LoadAsync();
            StateHasChanged();
        });
    }

    private TaskActor Actor => new(_myUserId, _myName, _isBoss, Clock.Now);

    // ---------- projects: related cards folded into one stack in each column ----------

    private List<ProjectSummary> _projects = [];

    /// <summary>Project stacks this person has open (remembered on their device; folded by default).</summary>
    private HashSet<int> _openProjects = [];

    /// <summary>The project filter: null for every card, 0 for cards with no project, or a project's number.</summary>
    private int? _projectFilter;

    /// <summary>Cards next to each other on the board: one card on its own, or a project's cards in this column.</summary>
    private record CardGroup(ProjectSummary? Project, List<TaskCard> Cards);

    /// <summary>
    /// A column's cards with each project's cards gathered into one group, placed where the project's first card is.
    /// </summary>
    private List<CardGroup> GroupByProject(List<TaskCard> cards)
    {
        var groups = new List<CardGroup>();
        var byProject = new Dictionary<int, CardGroup>();
        foreach (TaskCard card in cards)
        {
            ProjectSummary? project = card.ProjectId is int id ? _projects.FirstOrDefault(p => p.Project.Id == id) : null;
            if (project == null)
            {
                groups.Add(new CardGroup(null, [card]));
            }
            else if (byProject.TryGetValue(project.Project.Id, out CardGroup? group))
            {
                group.Cards.Add(card);
            }
            else
            {
                group = new CardGroup(project, [card]);
                byProject[project.Project.Id] = group;
                groups.Add(group);
            }
        }
        return groups;
    }

    private async Task LoadOpenProjectsAsync()
    {
        try
        {
            _openProjects = (await JS.InvokeAsync<int[]>("taskBoardPrefs.getOpenProjects")).ToHashSet();
            StateHasChanged();
        }
        catch (JSException)
        {
            // Nothing remembered: every stack starts folded
        }
    }

    private async Task ToggleProjectAsync(int projectId)
    {
        if (!_openProjects.Remove(projectId))
        {
            _openProjects.Add(projectId);
        }
        try
        {
            await JS.InvokeVoidAsync("taskBoardPrefs.setOpenProjects", _openProjects.ToArray());
        }
        catch (JSException)
        {
            // Not remembered this time; the board still works
        }
    }

    /// <summary>Whoever made a project, or a supervisor, can rename or delete it.</summary>
    private bool CanManage(TaskProject project) => _isBoss || project.CreatedById == _myUserId;

    private async Task EditProjectAsync(TaskProject project)
    {
        var parameters = new DialogParameters<ProjectDialog>
        {
            { d => d.Name, project.Name },
            { d => d.ProjectColor, project.Color },
            { d => d.IsNew, false }
        };
        IDialogReference dialog = await DialogService.ShowAsync<ProjectDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
        if (await dialog.Result is { Canceled: false, Data: ProjectDialog.ProjectDialogResult changed })
        {
            await AfterProjectChangeAsync(await TaskService.UpdateProjectAsync(_groupId, project.Id, changed.Name, changed.Color, Actor), "Project saved");
        }
    }

    private async Task DeleteProjectAsync(TaskProject project)
    {
        bool? sure = await DialogService.ShowMessageBoxAsync("Delete this project?",
            $"\"{project.Name}\" will be deleted. Its cards stay on the board, just without a project.",
            yesText: "Delete project", cancelText: "Cancel");
        if (sure == true)
        {
            await AfterProjectChangeAsync(await TaskService.DeleteProjectAsync(_groupId, project.Id, Actor), "Project deleted");
        }
    }

    private async Task AfterProjectChangeAsync(Result result, string done)
    {
        Snackbar.Add(result.Success ? done : result.Error, result.Success ? Severity.Success : Severity.Warning);
        if (result.Success)
        {
            await LoadAsync();
            Notifier.NotifyChanged(_groupId);
        }
    }

    private IEnumerable<TaskCard> CardsIn(TaskColumn column) => _cards
        .Where(c => c.Column == column)
        .Where(c => !_onlyMine || IsMine(c))
        .Where(c => _projectFilter == null || (_projectFilter == 0 ? c.ProjectId == null : c.ProjectId == _projectFilter))
        .OrderBy(c => c.Position);

    private bool IsMine(TaskCard c) => _me != null && c.People.Any(p => p.EmployeeId == _me.Id);

    /// <summary>After a change: tell the person if it didn't work, reload, and let everyone else know.</summary>
    /// <summary>
    /// Whether a card can go into the sprint: its story is approved, or a supervisor is moving it (which approves it,
    /// once the story is written).
    /// </summary>
    private bool CanLeaveBacklog(TaskCard card) => card.IsApproved || (_isBoss && TaskService.HasStory(card));

    // ---------- board or archive ----------

    private async Task ShowArchiveAsync(bool show)
    {
        _showArchive = show;
        await LoadAsync();
    }

    private async Task SearchAsync(string text)
    {
        _search = text;
        _archive = await TaskService.GetArchiveAsync(_groupId, _search);
    }

    // ---------- dragging ----------

    private void StartDrag(TaskCard card) => _dragging = card;

    private void EndDrag()
    {
        _dragging = null;
        _dragOver = null;
    }

    /// <summary>Dropped on a column: on top of <paramref name="before"/>, or at the bottom.</summary>
    private async Task DropAsync(TaskColumn column, TaskCard? before)
    {
        TaskCard? card = _dragging;
        EndDrag();
        if (card == null || before?.Id == card.Id)
        {
            return;
        }

        List<TaskCard> others = _cards.Where(c => c.Column == column && c.Id != card.Id).OrderBy(c => c.Position).ToList();
        int index = before == null ? others.Count : Math.Max(0, others.FindIndex(c => c.Id == before.Id));
        await MoveAsync(card, column, index);
    }

    private async Task MoveAsync(TaskCard card, TaskColumn column, int index = int.MaxValue)
    {
        await _actions.MoveAsync(card, column, index);
        await LoadAsync(); // even if it wasn't allowed, so the card snaps back where it was
    }

    // ---------- quick actions on a card (the same as on the Home page: see TaskCardActions) ----------

    private async Task PickUpAsync(TaskCard card) => await AfterActionAsync(_actions.PickUpAsync(card));

    private async Task ApproveStoryAsync(TaskCard card) => await AfterActionAsync(_actions.ApproveStoryAsync(card));

    private async Task ApproveWorkAsync(TaskCard card) => await AfterActionAsync(_actions.ApproveWorkAsync(card));

    private async Task SendBackAsync(TaskCard card) => await AfterActionAsync(_actions.SendBackAsync(card));

    // ---------- the card pop-up ----------

    private Task NewCardAsync() => OpenAsync(null);

    private async Task OpenAsync(TaskCard? card, string? startTab = null) =>
        await AfterActionAsync(_actions.OpenAsync(card, startTab));

    private async Task AfterActionAsync(Task<bool> action)
    {
        if (await action)
        {
            await LoadAsync();
        }
    }

    // ---------- how cards look ----------

    private static string ColumnName(TaskColumn c) => TaskCardDialog.ColumnName(c);

    private static string ColumnHint(TaskColumn c) => c switch
    {
        TaskColumn.Backlog => "Ideas and requests. A supervisor approves each story.",
        TaskColumn.ThisSprint => "Approved and ready to pick up.",
        TaskColumn.InProgress => "Being worked on now.",
        _ => "Done, waiting for a supervisor to approve."
    };

    private static string ColumnColor(TaskColumn c) => c switch
    {
        TaskColumn.Backlog => "#64748b",
        TaskColumn.ThisSprint => "#006eb6",
        TaskColumn.InProgress => "#7c3aed",
        _ => "#d97706"
    };

    private static string PriorityClass(TaskPriority p) => p.ToString().ToLowerInvariant();

    private string DueText(DateOnly due)
    {
        int days = due.DayNumber - _today.DayNumber;
        return days switch
        {
            < 0 => $"Overdue · {due:MMM d}",
            0 => "Due today",
            1 => "Due tomorrow",
            < 7 => $"Due {due:dddd}",
            _ => $"Due {due:MMM d}"
        };
    }

    public void Dispose() => Notifier.Changed -= OnBoardChanged;
}
