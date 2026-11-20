namespace Schedule.BlazorWebApp.Services;

/// <summary>
/// Tells everyone looking at a group's Tasks board that something changed (a card was added, moved, approved...),
/// so their board updates straight away without reloading. Shared by the whole app (one per server).
/// </summary>
public class TaskBoardNotifier
{
    /// <summary>Raised with the group's id.</summary>
    public event Action<int>? Changed;

    public void NotifyChanged(int groupId) => Changed?.Invoke(groupId);
}
