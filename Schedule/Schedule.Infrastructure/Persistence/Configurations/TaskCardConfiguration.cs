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

            builder.HasOne(t => t.Group)
                .WithMany()
                .HasForeignKey(t => t.GroupId);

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
