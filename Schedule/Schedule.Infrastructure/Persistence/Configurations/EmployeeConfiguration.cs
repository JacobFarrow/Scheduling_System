using Schedule.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
    {
        public void Configure(EntityTypeBuilder<Employee> builder)
        {
            builder.Property(e => e.UserId).HasMaxLength(450).IsRequired();
            builder.Property(e => e.Name).HasMaxLength(200).IsRequired();
            builder.Property(e => e.Color).HasMaxLength(9);
            builder.Property(e => e.PhotoVersion).HasMaxLength(40);

            builder.HasOne(e => e.Group)
                .WithMany(g => g.Members)
                .HasForeignKey(e => e.GroupId);

            // Someone can be in a group only once (supervisors can be in several different groups)
            builder.HasIndex(e => new { e.UserId, e.GroupId }).IsUnique();

            // Their team in the group (TeamService clears it before a team is deleted)
            builder.HasOne(e => e.Team)
                .WithMany(t => t.Members)
                .HasForeignKey(e => e.TeamId);
        }
    }

    public class GroupConfiguration : IEntityTypeConfiguration<Group>
    {
        public void Configure(EntityTypeBuilder<Group> builder)
        {
            builder.Property(g => g.Name).HasMaxLength(100).IsRequired();
            builder.Property(g => g.JoinCode).HasMaxLength(20).IsRequired();
            builder.HasIndex(g => g.JoinCode).IsUnique();
        }
    }
}

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class WorkTeamConfiguration : IEntityTypeConfiguration<WorkTeam>
    {
        public void Configure(EntityTypeBuilder<WorkTeam> builder)
        {
            builder.Property(t => t.Name).HasMaxLength(Schedule.Core.Services.TeamService.MaxName).IsRequired();
            builder.Property(t => t.Color).HasMaxLength(9);

            builder.HasOne(t => t.Group)
                .WithMany()
                .HasForeignKey(t => t.GroupId);

            builder.HasIndex(t => t.GroupId);
        }
    }
}
