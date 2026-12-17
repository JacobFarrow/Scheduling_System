using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class TaskCardConfiguration : IEntityTypeConfiguration<TaskCard>
    {
        public void Configure(EntityTypeBuilder<TaskCard> builder)
        {
            builder.Property(t => t.Title).HasMaxLength(TaskService.MaxTitle).IsRequired();
            builder.Property(t => t.Story).HasMaxLength(TaskService.MaxStory);
            builder.Property(t => t.Who).HasMaxLength(TaskService.MaxPart);
            builder.Property(t => t.What).HasMaxLength(TaskService.MaxPart);
            builder.Property(t => t.Why).HasMaxLength(TaskService.MaxPart);
            builder.Property(t => t.SentBackNote).HasMaxLength(TaskService.MaxNote);
            builder.Property(t => t.StoryStyle).HasConversion<string>().HasMaxLength(20);
            builder.Property(t => t.Column).HasConversion<string>().HasMaxLength(20);
            builder.Property(t => t.Priority).HasConversion<string>().HasMaxLength(20);
            builder.Property(t => t.ApprovedByName).HasMaxLength(200);
            builder.Property(t => t.SentBackByName).HasMaxLength(200);
            builder.Property(t => t.CompletedByName).HasMaxLength(200);
            builder.Property(t => t.ReviewStage).HasConversion<string>().HasMaxLength(20);
            builder.Property(t => t.PeerReviewedByName).HasMaxLength(200);
            builder.Property(t => t.TeamReviewedByName).HasMaxLength(200);

            builder.HasOne(t => t.Group)
                .WithMany()
                .HasForeignKey(t => t.GroupId);

            builder.HasOne(t => t.Supervisor)
                .WithMany()
                .HasForeignKey(t => t.SupervisorId);

            // Whoever picked up the current review step
            builder.HasOne(t => t.Reviewer)
                .WithMany()
                .HasForeignKey(t => t.ReviewerId);

            builder.HasIndex(t => new { t.GroupId, t.Column });
        }
    }

    public class TaskCardPersonConfiguration : IEntityTypeConfiguration<TaskCardPerson>
    {
        public void Configure(EntityTypeBuilder<TaskCardPerson> builder)
        {
            // The pair (card, person) is the key, so nobody is on a card twice
            builder.HasKey(p => new { p.TaskCardId, p.EmployeeId });

            builder.HasOne(p => p.TaskCard)
                .WithMany(t => t.People)
                .HasForeignKey(p => p.TaskCardId);

            builder.HasOne(p => p.Employee)
                .WithMany()
                .HasForeignKey(p => p.EmployeeId);
        }
    }
}

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class TaskChecklistItemConfiguration : IEntityTypeConfiguration<TaskChecklistItem>
    {
        public void Configure(EntityTypeBuilder<TaskChecklistItem> builder)
        {
            builder.Property(i => i.Text).HasMaxLength(TaskService.MaxChecklistItem).IsRequired();
            builder.Property(i => i.DoneByName).HasMaxLength(200);

            builder.HasOne(i => i.TaskCard)
                .WithMany(t => t.Checklist)
                .HasForeignKey(i => i.TaskCardId);
        }
    }

    public class TaskCommentConfiguration : IEntityTypeConfiguration<TaskComment>
    {
        public void Configure(EntityTypeBuilder<TaskComment> builder)
        {
            builder.Property(c => c.Text).HasMaxLength(TaskService.MaxComment).IsRequired();
            builder.Ignore(c => c.IsFromSupervisor);

            builder.HasOne(c => c.TaskCard)
                .WithMany(t => t.Comments)
                .HasForeignKey(c => c.TaskCardId);
        }
    }

    public class TaskEventConfiguration : IEntityTypeConfiguration<TaskEvent>
    {
        public void Configure(EntityTypeBuilder<TaskEvent> builder)
        {
            builder.Property(e => e.Text).HasMaxLength(500).IsRequired();

            builder.HasOne(e => e.TaskCard)
                .WithMany(t => t.History)
                .HasForeignKey(e => e.TaskCardId);
        }
    }
}

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class TaskAttachmentConfiguration : IEntityTypeConfiguration<TaskAttachment>
    {
        public void Configure(EntityTypeBuilder<TaskAttachment> builder)
        {
            builder.Property(a => a.Name).HasMaxLength(TaskService.MaxAttachmentName).IsRequired();
            builder.Property(a => a.Url).HasMaxLength(TaskService.MaxUrl);
            builder.Property(a => a.ContentType).HasMaxLength(50);
            builder.Ignore(a => a.IsImage);
            builder.Ignore(a => a.IsLink);
            builder.Ignore(a => a.IsDocument);

            builder.HasOne(a => a.TaskComment)
                .WithMany(c => c.Attachments)
                .HasForeignKey(a => a.TaskCommentId);

            builder.HasOne(a => a.TaskCard)
                .WithMany(t => t.Attachments)
                .HasForeignKey(a => a.TaskCardId);
        }
    }
}

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class TaskProjectConfiguration : IEntityTypeConfiguration<TaskProject>
    {
        public void Configure(EntityTypeBuilder<TaskProject> builder)
        {
            builder.Property(p => p.Name).HasMaxLength(TaskService.MaxProjectName).IsRequired();
            builder.Property(p => p.Color).HasMaxLength(20).IsRequired();

            builder.HasOne(p => p.Group)
                .WithMany()
                .HasForeignKey(p => p.GroupId);

            builder.HasMany(p => p.Cards)
                .WithOne(c => c.Project)
                .HasForeignKey(c => c.ProjectId);
        }
    }
}
