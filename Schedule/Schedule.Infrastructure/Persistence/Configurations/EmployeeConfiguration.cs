using Byui.Schedule.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Byui.Schedule.Infrastructure.Persistence.Configurations
{
    public class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
    {
        public void Configure(EntityTypeBuilder<Employee> builder)
        {
            builder.Property(e => e.INumber).HasMaxLength(20).IsRequired();
            builder.HasIndex(e => e.INumber).IsUnique();

            builder.Property(e => e.Name).HasMaxLength(200).IsRequired();
        }
    }
}
