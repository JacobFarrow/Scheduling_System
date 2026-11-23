using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
    {
        public void Configure(EntityTypeBuilder<Notification> builder)
        {
            builder.Property(n => n.Text).HasMaxLength(Notify.MaxText).IsRequired();
            builder.Property(n => n.Detail).HasMaxLength(Notify.MaxDetail);
            builder.Property(n => n.Link).HasMaxLength(300);
            builder.Property(n => n.RecipientUserId).HasMaxLength(450);
            builder.Property(n => n.Kind).HasConversion<string>().HasMaxLength(30);

            builder.HasOne(n => n.Employee)
                .WithMany()
                .HasForeignKey(n => n.EmployeeId);

            builder.HasIndex(n => new { n.EmployeeId, n.ReadOn });
        }
    }
}
