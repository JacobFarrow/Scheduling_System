using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class SpiritualThoughtConfiguration : IEntityTypeConfiguration<SpiritualThought>
    {
        public void Configure(EntityTypeBuilder<SpiritualThought> builder)
        {
            builder.Property(t => t.Thought).HasMaxLength(SpiritualThoughtService.MaxThought).IsRequired();
            builder.Property(t => t.Invitation).HasMaxLength(SpiritualThoughtService.MaxInvitation);

            builder.HasOne(t => t.Group)
                .WithMany()
                .HasForeignKey(t => t.GroupId);

            builder.HasOne(t => t.GivenBy)
                .WithMany()
                .HasForeignKey(t => t.GivenById);

            // One thought per group per week
            builder.HasIndex(t => new { t.GroupId, t.WeekStart }).IsUnique();
        }
    }

    public class ThoughtResponseConfiguration : IEntityTypeConfiguration<ThoughtResponse>
    {
        public void Configure(EntityTypeBuilder<ThoughtResponse> builder)
        {
            builder.Property(r => r.Text).HasMaxLength(SpiritualThoughtService.MaxResponse).IsRequired();

            builder.HasOne(r => r.SpiritualThought)
                .WithMany(t => t.Responses)
                .HasForeignKey(r => r.SpiritualThoughtId);

            builder.HasOne(r => r.Employee)
                .WithMany()
                .HasForeignKey(r => r.EmployeeId);
        }
    }
}
