namespace Schedule.Core.Entities.Enums
{
    /// <summary>The columns on the Tasks board, left to right. Done cards leave the board for the archive.</summary>
    public enum TaskColumn
    {
        Backlog = 1,
        ThisSprint = 2,
        InProgress = 3,
        Review = 4,
        Done = 5
    }

    /// <summary>How urgent a card is (optional).</summary>
    public enum TaskPriority
    {
        Low = 1,
        Normal = 2,
        High = 3,
        Urgent = 4
    }

    /// <summary>How the card's story is written.</summary>
    public enum StoryStyle
    {
        /// <summary>Written however they like.</summary>
        FreeText = 1,

        /// <summary>"As a [who], I want [what], so that [why]".</summary>
        WhoWhatWhy = 2
    }
}
