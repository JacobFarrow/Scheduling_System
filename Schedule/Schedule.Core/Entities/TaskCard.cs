using System;
using System.Collections.Generic;
using Schedule.Core.Entities.Common;
using Schedule.Core.Entities.Enums;

namespace Schedule.Core.Entities
{
    /// <summary>
    /// A card on the group's Tasks board, like the cards on the board in the office: a title on the front,
    /// and a story on the back (the who, what and why) that a supervisor approves before it goes into the sprint.
    /// </summary>
    public class TaskCard : AuditableEntity
    {
        public int Id { get; set; }

        public int GroupId { get; set; }
        public Group Group { get; set; }

        /// <summary>The short name on the front of the card.</summary>
        public string Title { get; set; }

        /// <summary>Whether the story is free text or the who / what / why template.</summary>
        public StoryStyle StoryStyle { get; set; } = StoryStyle.FreeText;

        /// <summary>The story, when it's written as free text.</summary>
        public string Story { get; set; }

        /// <summary>The story, when it's written with the template: "As a [Who], I want [What], so that [Why]".</summary>
        public string Who { get; set; }
        public string What { get; set; }
        public string Why { get; set; }

        public TaskColumn Column { get; set; } = TaskColumn.Backlog;

        /// <summary>Its place in the column, top to bottom (0 is the top).</summary>
        public int Position { get; set; }

        /// <summary>Optional.</summary>
        public TaskPriority? Priority { get; set; }

        /// <summary>Optional.</summary>
        public DateOnly? DueDate { get; set; }

        /// <summary>How much work it is, from 1 (small) to 5 (big), like story points. Optional.</summary>
        public int? Weight { get; set; }

        /// <summary>
        /// The supervisor looking after the card (they set themselves): it shows on their Tasks page and they hear when
        /// it's ready for review. Every supervisor still sees the card. Null until a supervisor takes it on.
        /// </summary>
        public int? SupervisorId { get; set; }
        public Employee Supervisor { get; set; }

        /// <summary>The project it belongs to, if any (its cards fold into one stack in each column).</summary>
        public int? ProjectId { get; set; }
        public TaskProject Project { get; set; }

        // ---------- the story's approval (a supervisor, before it can go into the sprint) ----------
        public bool IsApproved { get; set; }
        public string ApprovedById { get; set; }
        public string ApprovedByName { get; set; }
        public DateTimeOffset? ApprovedOn { get; set; }

        // ---------- the review steps (see ReviewStage) ----------
        /// <summary>Which review step it's at while in Review (null anywhere else).</summary>
        public ReviewStage? ReviewStage { get; set; }

        /// <summary>Who picked up the current review step (one person does each step), or null while nobody has.</summary>
        public int? ReviewerId { get; set; }
        public Employee Reviewer { get; set; }

        /// <summary>Who approved the peer and team reviews this time round (cleared when it goes back to Work in progress).</summary>
        public int? PeerReviewerId { get; set; }
        public string PeerReviewedByName { get; set; }
        public int? TeamReviewerId { get; set; }
        public string TeamReviewedByName { get; set; }

        // ---------- sent back from Review ----------
        /// <summary>Why a supervisor sent it back from Review (cleared when it's finished).</summary>
        public string SentBackNote { get; set; }
        public string SentBackByName { get; set; }
        public DateTimeOffset? SentBackOn { get; set; }

        // ---------- finished (approved out of Review, now in the archive) ----------
        public DateTimeOffset? CompletedOn { get; set; }
        public string CompletedByName { get; set; }

        /// <summary>Who is working on it (one or more people, or nobody yet).</summary>
        public List<TaskCardPerson> People { get; set; } = new();

        /// <summary>The small steps to tick off.</summary>
        public List<TaskChecklistItem> Checklist { get; set; } = new();

        public List<TaskComment> Comments { get; set; } = new();

        /// <summary>Pictures (screenshots) and links added to the card.</summary>
        public List<TaskAttachment> Attachments { get; set; } = new();

        /// <summary>Everything that happened to the card, oldest first.</summary>
        public List<TaskEvent> History { get; set; } = new();
    }

    /// <summary>"This person is on this card." One row per person per card.</summary>
    public class TaskCardPerson
    {
        public int TaskCardId { get; set; }
        public TaskCard TaskCard { get; set; }

        public int EmployeeId { get; set; }
        public Employee Employee { get; set; }
    }
}
