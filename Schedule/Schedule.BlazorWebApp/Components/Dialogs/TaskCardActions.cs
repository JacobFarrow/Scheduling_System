using Schedule.BlazorWebApp.Services;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Enums;
using Schedule.Core.Services;
using MudBlazor;
using TaskDialogAction = Schedule.BlazorWebApp.Components.Dialogs.TaskCardDialog.TaskDialogAction;
using TaskDialogResult = Schedule.BlazorWebApp.Components.Dialogs.TaskCardDialog.TaskDialogResult;

namespace Schedule.BlazorWebApp.Components.Dialogs;

/// <summary>
/// Opens a Tasks card's pop-up and does what was chosen in it (save, approve, send back...), and the quick actions on
/// a card. Used on the Tasks board and on the Home page, so a card works the same wherever it's opened. Every change
/// tells other open pages showing the board to update.
/// </summary>
public sealed class TaskCardActions(IDialogService dialogs, TaskService tasks, ISnackbar snackbar, TaskBoardNotifier notifier, IClock clock)
{
    public int GroupId { get; set; }
    public List<Employee> People { get; set; } = [];
    public bool IsBoss { get; set; }
    public Employee? Me { get; set; }
    public string MyUserId { get; set; } = "";
    public string MyName { get; set; } = "";

    private TaskActor Actor => new(MyUserId, MyName, IsBoss, clock.Now);

    /// <summary>Opens a card by its number (e.g. from a link). Returns true if anything changed.</summary>
    public async Task<bool> OpenAsync(int cardId, string? startTab = null)
    {
        TaskCard? card = await tasks.GetAsync(GroupId, cardId);
        if (card == null)
        {
            snackbar.Add("That card could not be found. It may have been deleted.", Severity.Info);
            return false;
        }
        return await OpenAsync(card, startTab);
    }

    /// <summary>Opens a card (or a new one, for null). Returns true if anything changed.</summary>
    public async Task<bool> OpenAsync(TaskCard? card, string? startTab = null)
    {
        if (GroupId == 0)
        {
            return false;
        }

        var parameters = new DialogParameters<TaskCardDialog>
        {
            { d => d.Card, card },
            { d => d.People, People },
            { d => d.Projects, await tasks.GetProjectsAsync(GroupId) },
            { d => d.IsBoss, IsBoss },
            { d => d.MyEmployeeId, Me?.Id },
            { d => d.MyUserId, MyUserId },
            { d => d.MyName, MyName },
            { d => d.GroupId, GroupId },
            { d => d.StartTab, startTab }
        };
        IDialogReference dialog = await dialogs.ShowAsync<TaskCardDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Large });
        if (await dialog.Result is not { Canceled: false, Data: TaskDialogResult choice })
        {
            return false;
        }

        if (card == null)
        {
            var (created, _) = await tasks.CreateAsync(GroupId, choice.Input!, bySupervisor: IsBoss);
            return Done(created, "Card added to the Backlog" + (IsBoss ? "" : ". A supervisor will approve its story."));
        }

        switch (choice.Action)
        {
            case TaskDialogAction.Delete:
                bool? sure = await dialogs.ShowMessageBoxAsync("Delete this card?",
                    $"\"{card.Title}\" will be deleted for good. If it's finished, approve it from Review instead so it's kept in Completed.",
                    yesText: "Delete", cancelText: "Cancel");
                return sure == true && Done(await tasks.DeleteAsync(GroupId, card.Id, Actor), "Card deleted");

            case TaskDialogAction.Restore:
                return Done(await tasks.RestoreAsync(GroupId, card.Id, Actor), "Back on the board, at the top of the Backlog");
        }

        // Save any changes first, then do what was asked
        Result saved = await tasks.UpdateAsync(GroupId, card.Id, choice.Input!, bySupervisor: IsBoss);
        if (!saved.Success || choice.Action == TaskDialogAction.Save)
        {
            return Done(saved, "Card saved");
        }

        return choice.Action switch
        {
            TaskDialogAction.ApproveStory => await ApproveStoryAsync(card),
            TaskDialogAction.UnapproveStory => await UnapproveStoryAsync(card),
            TaskDialogAction.ApproveWork => await ApproveWorkAsync(card),
            TaskDialogAction.SendBack => await SendBackAsync(card),
            TaskDialogAction.TakeReview => await TakeReviewAsync(card),
            TaskDialogAction.ApproveReview => await ApproveReviewAsync(card),
            TaskDialogAction.DropReview => await DropReviewAsync(card),
            TaskDialogAction.MarkDone => await MarkDoneAsync(card),
            TaskDialogAction.SetReviewStage when choice.Stage is ReviewStage stage => await SetReviewStageAsync(card, stage),
            _ => true
        };
    }

    // ---------- quick actions ----------

    public async Task<bool> ApproveStoryAsync(TaskCard card) =>
        Done(await tasks.ApproveStoryAsync(GroupId, card.Id, Actor),
            card.Column == TaskColumn.Backlog ? $"Story approved, and \"{card.Title}\" moved to This sprint" : "Story approved");

    /// <summary>A supervisor sets themselves as the card's supervisor, or stops.</summary>
    public async Task<bool> SuperviseAsync(TaskCard card, bool me) =>
        Done(await tasks.SetSupervisorAsync(GroupId, card.Id, me ? Me?.Id : null, Actor),
            me ? $"You're the supervisor of \"{card.Title}\"" : "You're no longer its supervisor");

    public async Task<bool> UnapproveStoryAsync(TaskCard card) =>
        Done(await tasks.UnapproveStoryAsync(GroupId, card.Id, Actor),
            card.Column == TaskColumn.ThisSprint ? "Approval undone. The card is back in the Backlog." : "Approval undone");

    public async Task<bool> ApproveWorkAsync(TaskCard card) =>
        Done(await tasks.ApproveWorkAsync(GroupId, card.Id, Actor), $"\"{card.Title}\" is finished and in Completed");

    /// <summary>
    /// A supervisor overrides and finishes a card now, from any column, skipping its story and reviews. Asks first
    /// unless it's already waiting for their own review (where it's the usual Approve as finished).
    /// </summary>
    public async Task<bool> MarkDoneAsync(TaskCard card)
    {
        bool usual = card.Column == TaskColumn.Review && card.ReviewStage is null or ReviewStage.Supervisor;
        if (!usual)
        {
            string skipping = card.Column == TaskColumn.Review
                ? "It hasn't finished its peer and team reviews."
                : $"It's in {TaskService.ColumnName(card.Column)} and hasn't been reviewed.";
            bool? sure = await dialogs.ShowMessageBoxAsync("Mark it done?",
                $"\"{card.Title}\" will go straight to Completed. {skipping} You can put it back on the board from Completed.",
                yesText: "Mark done", cancelText: "Cancel");
            if (sure != true)
            {
                return false;
            }
        }
        return await ApproveWorkAsync(card);
    }

    /// <summary>A supervisor overrides and puts a card on any review step (moving it into Review if it isn't there).</summary>
    public async Task<bool> SetReviewStageAsync(TaskCard card, ReviewStage stage) =>
        Done(await tasks.SetReviewStageAsync(GroupId, card.Id, stage, Actor),
            $"\"{card.Title}\" is on {TaskService.StageName(stage).ToLowerInvariant()}");

    /// <summary>
    /// A supervisor sends a card back: to Work in progress (the usual; it then goes through every review step again), or
    /// keeping it in its review step for a small fix.
    /// </summary>
    public async Task<bool> SendBackAsync(TaskCard card)
    {
        var parameters = new DialogParameters<SendBackDialog>
        {
            { d => d.CardTitle, card.Title },
            { d => d.StageName, TaskService.StageName(card.ReviewStage ?? ReviewStage.Supervisor) }
        };
        IDialogReference dialog = await dialogs.ShowAsync<SendBackDialog>(null, parameters,
            new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small });
        if (await dialog.Result is not { Canceled: false, Data: SendBackDialog.SendBackChoice choice })
        {
            return false;
        }
        return Done(await tasks.SendBackAsync(GroupId, card.Id, choice.Note, Actor, choice.KeepInReview),
            choice.KeepInReview ? "Changes asked for. It stays in review until you finish it." : "Sent back to Work in progress");
    }

    // ---------- the review steps ----------

    /// <summary>Picks up the card's current review step, so others know it's being done.</summary>
    public async Task<bool> TakeReviewAsync(TaskCard card) =>
        Done(await tasks.TakeReviewAsync(GroupId, card.Id, Actor), $"You're doing the {Step(card)} of \"{card.Title}\"");

    /// <summary>Approves the current review step: on to the next one, or finished after the supervisor review.</summary>
    public async Task<bool> ApproveReviewAsync(TaskCard card)
    {
        ReviewStage stage = card.ReviewStage ?? ReviewStage.Supervisor;
        string message = stage switch
        {
            ReviewStage.Peer => $"Peer review approved. \"{card.Title}\" moves on to team review.",
            ReviewStage.Team => $"Team review approved. \"{card.Title}\" moves on to supervisor review.",
            _ => $"\"{card.Title}\" is finished and in Completed"
        };
        return Done(await tasks.ApproveReviewAsync(GroupId, card.Id, Actor), message);
    }

    /// <summary>Lets the current review step go, for someone else to do.</summary>
    public async Task<bool> DropReviewAsync(TaskCard card) =>
        Done(await tasks.DropReviewAsync(GroupId, card.Id, Actor), "Someone else can pick up the review now");

    private static string Step(TaskCard card) => TaskService.StageName(card.ReviewStage ?? ReviewStage.Supervisor).ToLowerInvariant();

    /// <summary>Moves a card to a column (a supervisor moving it out of the Backlog approves its story).</summary>
    public async Task<bool> MoveAsync(TaskCard card, TaskColumn column, int index = int.MaxValue)
    {
        bool approving = IsBoss && !card.IsApproved && card.Column == TaskColumn.Backlog && column != TaskColumn.Backlog;
        Result result = await tasks.MoveAsync(GroupId, card.Id, column, index, Actor);
        string? message = !result.Success || card.Column == column ? null
            : approving ? $"Story approved, and \"{card.Title}\" moved to {TaskService.ColumnName(column)}"
            : column == TaskColumn.Review ? $"\"{card.Title}\" is in Review, waiting for a peer review."
            : null;
        return Done(result, message);
    }

    public async Task<bool> PickUpAsync(TaskCard card) =>
        Me != null && Done(await tasks.PickUpAsync(GroupId, card.Id, Me.Id), "You're on this card");

    /// <summary>Shows how it went, and tells other pages showing the board when something changed.</summary>
    private bool Done(Result result, string? success)
    {
        if (!result.Success)
        {
            snackbar.Add(result.Error, Severity.Warning);
            return false;
        }
        if (success != null)
        {
            snackbar.Add(success, Severity.Success);
        }
        notifier.NotifyChanged(GroupId);
        return true;
    }
}
