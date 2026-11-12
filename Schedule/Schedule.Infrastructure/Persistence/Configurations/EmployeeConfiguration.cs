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
            builder.HasIndex(e => e.UserId).IsUnique();

            builder.Property(e => e.Name).HasMaxLength(200).IsRequired();
        }
    }
}
