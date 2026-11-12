using Byui.Schedule.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Byui.Schedule.Infrastructure.Persistence.Configurations
{
    public class DefaultShiftConfiguration : IEntityTypeConfiguration<DefaultShift>
    {
        public void Configure(EntityTypeBuilder<DefaultShift> builder)
        {
            builder.Ignore(s => s.Hours);

            builder.HasOne(s => s.Employee)
                .WithMany(e => e.DefaultShifts)
                .HasForeignKey(s => s.EmployeeId);

            builder.HasIndex(s => new { s.EmployeeId, s.DayOfWeek });
        }
    }
}
