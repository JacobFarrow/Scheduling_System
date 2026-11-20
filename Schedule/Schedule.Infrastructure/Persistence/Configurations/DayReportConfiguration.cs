using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class DayReportConfiguration : IEntityTypeConfiguration<DayReport>
    {
        public void Configure(EntityTypeBuilder<DayReport> builder)
        {
            builder.Property(r => r.Text).HasMaxLength(DayReportService.MaxLength).IsRequired();

            builder.HasOne(r => r.Employee)
                .WithMany()
                .HasForeignKey(r => r.EmployeeId);

            // One report per person per day
            builder.HasIndex(r => new { r.EmployeeId, r.Date }).IsUnique();
        }
    }
}

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class DayReportCardConfiguration : IEntityTypeConfiguration<DayReportCard>
    {
        public void Configure(EntityTypeBuilder<DayReportCard> builder)
        {
            // The pair (report, card) is the key, so a card is only listed once per report
            builder.HasKey(c => new { c.DayReportId, c.TaskCardId });

            builder.HasOne(c => c.DayReport)
                .WithMany(r => r.Cards)
                .HasForeignKey(c => c.DayReportId);

            builder.HasOne(c => c.TaskCard)
                .WithMany()
                .HasForeignKey(c => c.TaskCardId);
        }
    }
}
