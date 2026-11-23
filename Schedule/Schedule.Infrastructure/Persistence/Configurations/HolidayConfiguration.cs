using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class HolidayConfiguration : IEntityTypeConfiguration<Holiday>
    {
        public void Configure(EntityTypeBuilder<Holiday> builder)
        {
            builder.Property(h => h.Name).HasMaxLength(HolidayService.MaxName).IsRequired();

            builder.HasOne(h => h.Group)
                .WithMany()
                .HasForeignKey(h => h.GroupId);

            builder.HasIndex(h => new { h.GroupId, h.Date });
        }
    }
}
