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

    [CascadingParameter] private Task<AuthenticationState> AuthState { get; set; } = default!;

    private int _groupId;
    private Employee? _me;
    private bool _isBoss;
    private string _myUserId = "";
    private string _myName = "";
    private bool _loading = true;

    private List<TaskCard> _cards = [];
    private List<Employee> _people = [];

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
            Notifier.Changed += OnBoardChanged;
            await LoadAsync();
        }
        _loading = false;
    }

    private async Task LoadAsync()
    {
        _cards = await TaskService.GetBoardAsync(_groupId);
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

    private IEnumerable<TaskCard> CardsIn(TaskColumn column) => _cards
        .Where(c => c.Column == column)
        .Where(c => !_onlyMine || IsMine(c))
        .OrderBy(c => c.Position);

    private bool IsMine(TaskCard c) => _me != null && c.People.Any(p => p.EmployeeId == _me.Id);

    /// <summary>After a change: tell the person if it didn't work, reload, and let everyone else know.</summary>
    private async Task AfterAsync(Result result, string? success)
    {
        if (!result.Success)
        {
            Snackbar.Add(result.Error, Severity.Warning);
        }
        else if (success != null)
        {
            Snackbar.Add(success, Severity.Success);
        }
        await LoadAsync();
        if (result.Success)
        {
            Notifier.NotifyChanged(_groupId);
        }
    }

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
        Result result = await TaskService.MoveAsync(_groupId, card.Id, column, index);
        string? message = result.Success && card.Column != column
            ? column == TaskColumn.Review ? $"\"{card.Title}\" is ready for a supervisor to review" : null
            : null;
        await AfterAsync(result, message);
    }

    // ---------- quick actions on a card ----------

    private async Task PickUpAsync(TaskCard card)
    {
        if (_me != null)
        {
            await AfterAsync(await TaskService.PickUpAsync(_groupId, card.Id, _me.Id), "You're on this card");
        }
    }

    private async Task ApproveStoryAsync(TaskCard card) =>
        await AfterAsync(await TaskService.ApproveStoryAsync(_groupId, card.Id, Actor), "Story approved");

    private async Task ApproveWorkAsync(TaskCard card) =>
        await AfterAsync(await TaskService.ApproveWorkAsync(_groupId, card.Id, Actor), $"\"{card.Title}\" is finished and in the archive");

    private async Task SendBackAsync(TaskCard card)
    {
        var parameters = new DialogParameters<TextPromptDialog>
        {
            { d => d.Title, "Send it back" },
            { d => d.Message, $"\"{card.Title}\" goes back to Work in progress. Say what still needs doing, so they know what to fix." },
            { d => d.Label, "What still needs doing?" },
            { d => d.ConfirmText, "Send back" }
        };
        IDialogReference dialog = await DialogService.ShowAsync<TextPromptDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false, Data: string note })
        {
            await AfterAsync(await TaskService.SendBackAsync(_groupId, card.Id, note, Actor), "Sent back to Work in progress");
        }
    }

    // ---------- the card pop-up ----------

    private Task NewCardAsync() => OpenAsync(null);

    private async Task OpenAsync(TaskCard? card, string? startTab = null)
    {
        if (_groupId == 0)
        {
            return;
        }

        var parameters = new DialogParameters<TaskCardDialog>
        {
            { d => d.Card, card },
            { d => d.People, _people },
            { d => d.IsBoss, _isBoss },
            { d => d.MyEmployeeId, _me?.Id },
            { d => d.MyUserId, _myUserId },
            { d => d.MyName, _myName },
            { d => d.GroupId, _groupId },
            { d => d.StartTab, startTab }
        };
        IDialogReference dialog = await DialogService.ShowAsync<TaskCardDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Large });
        if (await dialog.Result is not { Canceled: false, Data: TaskDialogResult choice })
        {
            return;
        }

        if (card == null)
        {
            var (created, _) = await TaskService.CreateAsync(_groupId, choice.Input!);
            await AfterAsync(created, "Card added to the Backlog" + (_isBoss ? "" : ". A supervisor will approve its story."));
            return;
        }

        switch (choice.Action)
        {
            case TaskDialogAction.Delete:
                bool? sure = await DialogService.ShowMessageBoxAsync("Delete this card?",
                    $"\"{card.Title}\" will be deleted for good. If it's finished, approve it from Review instead so it's kept in the archive.",
                    yesText: "Delete", cancelText: "Cancel");
                if (sure == true)
                {
                    await AfterAsync(await TaskService.DeleteAsync(_groupId, card.Id, Actor), "Card deleted");
                }
                return;

            case TaskDialogAction.Restore:
                await AfterAsync(await TaskService.RestoreAsync(_groupId, card.Id, Actor), "Back on the board, at the top of the Backlog");
                return;
        }

        // Save any changes first, then do what was asked
        Result saved = await TaskService.UpdateAsync(_groupId, card.Id, choice.Input!);
        if (!saved.Success || choice.Action == TaskDialogAction.Save)
        {
            await AfterAsync(saved, "Card saved");
            return;
        }

        switch (choice.Action)
        {
            case TaskDialogAction.ApproveStory:
                await ApproveStoryAsync(card);
                break;
            case TaskDialogAction.ApproveWork:
                await ApproveWorkAsync(card);
                break;
            case TaskDialogAction.SendBack:
                await SendBackAsync(card);
                break;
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
