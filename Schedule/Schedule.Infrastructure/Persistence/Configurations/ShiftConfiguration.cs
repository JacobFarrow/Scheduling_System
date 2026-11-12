using Byui.Schedule.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Byui.Schedule.Infrastructure.Persistence.Configurations
{
    public class ShiftConfiguration : IEntityTypeConfiguration<Shift>
    {
        public void Configure(EntityTypeBuilder<Shift> builder)
        {
            builder.HasOne(s => s.Employee)
                .WithMany(e => e.Shifts)
                .HasForeignKey(s => s.EmployeeId);

            // Fast lookups of "this person's shifts around this date"
            builder.HasIndex(s => new { s.EmployeeId, s.Date });
        }
    }

    public class ShiftSkipConfiguration : IEntityTypeConfiguration<ShiftSkip>
    {
        public void Configure(EntityTypeBuilder<ShiftSkip> builder)
        {
            builder.HasOne(k => k.Shift)
                .WithMany(s => s.Skips)
                .HasForeignKey(k => k.ShiftId);

            // A shift can only be skipped once per date
            builder.HasIndex(k => new { k.ShiftId, k.Date }).IsUnique();
        }
    }
}
