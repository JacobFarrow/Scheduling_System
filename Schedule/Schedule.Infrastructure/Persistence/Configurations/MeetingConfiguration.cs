using Byui.Schedule.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Byui.Schedule.Infrastructure.Persistence.Configurations
{
    public class MeetingConfiguration : IEntityTypeConfiguration<Meeting>
    {
        public void Configure(EntityTypeBuilder<Meeting> builder)
        {
            builder.Property(m => m.Title).HasMaxLength(200).IsRequired();
            builder.Property(m => m.Description).HasMaxLength(2000);
            builder.Property(m => m.Location).HasMaxLength(200);
            builder.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);

            builder.HasIndex(m => m.Date);
        }
    }

    public class MeetingAttendeeConfiguration : IEntityTypeConfiguration<MeetingAttendee>
    {
        public void Configure(EntityTypeBuilder<MeetingAttendee> builder)
        {
            // The pair (meeting, employee) is the key, so nobody can be invited twice
            builder.HasKey(a => new { a.MeetingId, a.EmployeeId });

            builder.HasOne(a => a.Meeting)
                .WithMany(m => m.Attendees)
                .HasForeignKey(a => a.MeetingId);

            builder.HasOne(a => a.Employee)
                .WithMany(e => e.Meetings)
                .HasForeignKey(a => a.EmployeeId);
        }
    }
}
