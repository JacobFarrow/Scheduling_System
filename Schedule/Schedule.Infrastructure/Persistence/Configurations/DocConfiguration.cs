using Schedule.Core.Entities;
using Schedule.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class DocConfiguration : IEntityTypeConfiguration<Doc>
    {
        public void Configure(EntityTypeBuilder<Doc> builder)
        {
            builder.Property(d => d.Title).HasMaxLength(DocService.MaxTitle).IsRequired();
            builder.Property(d => d.SourceFileName).HasMaxLength(TaskService.MaxAttachmentName);

            builder.HasOne(d => d.Group)
                .WithMany()
                .HasForeignKey(d => d.GroupId);

            builder.HasOne(d => d.Project)
                .WithMany()
                .HasForeignKey(d => d.ProjectId);

            builder.HasOne(d => d.TaskCard)
                .WithMany()
                .HasForeignKey(d => d.TaskCardId);

            builder.HasIndex(d => new { d.GroupId, d.TaskCardId });
        }
    }

    public class DocVersionConfiguration : IEntityTypeConfiguration<DocVersion>
    {
        public void Configure(EntityTypeBuilder<DocVersion> builder)
        {
            builder.Property(v => v.FileName).HasMaxLength(TaskService.MaxAttachmentName).IsRequired();
            builder.Property(v => v.Data).IsRequired();

            builder.HasOne(v => v.Doc)
                .WithMany(d => d.Versions)
                .HasForeignKey(v => v.DocId);
        }
    }
}
