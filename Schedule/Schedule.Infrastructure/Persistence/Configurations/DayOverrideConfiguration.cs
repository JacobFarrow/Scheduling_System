using Byui.Schedule.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Byui.Schedule.Infrastructure.Persistence.Configurations
{
    public class DayOverrideConfiguration : IEntityTypeConfiguration<DayOverride>
    {
        public void Configure(EntityTypeBuilder<DayOverride> builder)
        {
            builder.Property(o => o.Note).HasMaxLength(500);

            builder.HasOne(o => o.Employee)
                .WithMany(e => e.DayOverrides)
                .HasForeignKey(o => o.EmployeeId);

            // Only one override per employee per date
            builder.HasIndex(o => new { o.EmployeeId, o.Date }).IsUnique();
        }
    }

    public class DayOverrideBlockConfiguration : IEntityTypeConfiguration<DayOverrideBlock>
    {
        public void Configure(EntityTypeBuilder<DayOverrideBlock> builder)
        {
            builder.Ignore(b => b.Hours);

            builder.HasOne(b => b.DayOverride)
                .WithMany(o => o.Blocks)
                .HasForeignKey(b => b.DayOverrideId);
        }
    }
}
