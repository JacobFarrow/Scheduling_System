using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class AnnouncementConfiguration : IEntityTypeConfiguration<Announcement>
    {
        public void Configure(EntityTypeBuilder<Announcement> builder)
        {
            builder.Property(a => a.Message).HasMaxLength(AnnouncementService.MaxLength).IsRequired();
            builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);

            builder.HasOne(a => a.Group)
                .WithMany()
                .HasForeignKey(a => a.GroupId);

            builder.HasIndex(a => new { a.GroupId, a.EndsOn });
        }
    }
}
