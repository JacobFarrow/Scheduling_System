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

            // Folders are emptied before they're deleted, so nothing cascades
            builder.HasOne(d => d.Folder)
                .WithMany()
                .HasForeignKey(d => d.FolderId)
                .OnDelete(DeleteBehavior.Restrict);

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

            builder.HasIndex(v => v.TaskAttachmentId);
        }
    }

    public class DocFolderConfiguration : IEntityTypeConfiguration<DocFolder>
    {
        public void Configure(EntityTypeBuilder<DocFolder> builder)
        {
            builder.Property(f => f.Name).HasMaxLength(DocService.MaxFolderName).IsRequired();

            builder.HasOne(f => f.Group)
                .WithMany()
                .HasForeignKey(f => f.GroupId);

            // Folders are emptied before they're deleted, and project and card folders let go of theirs first,
            // so nothing cascades
            builder.HasOne(f => f.Parent)
                .WithMany()
                .HasForeignKey(f => f.ParentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(f => f.Project)
                .WithMany()
                .HasForeignKey(f => f.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasOne(f => f.TaskCard)
                .WithMany()
                .HasForeignKey(f => f.TaskCardId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(f => new { f.GroupId, f.ParentId });
        }
    }
}

namespace Schedule.Infrastructure.Persistence.Configurations
{
    public class DocFeedbackConfiguration : IEntityTypeConfiguration<DocFeedback>
    {
        public void Configure(EntityTypeBuilder<DocFeedback> builder)
        {
            builder.Property(f => f.Text).HasMaxLength(DocService.MaxFeedback).IsRequired();
            builder.Property(f => f.Quote).HasMaxLength(DocService.MaxQuote);
            builder.Property(f => f.QuotePrefix).HasMaxLength(DocService.MaxQuoteContext);
            builder.Property(f => f.QuoteSuffix).HasMaxLength(DocService.MaxQuoteContext);
            builder.Property(f => f.Color).HasMaxLength(9);
            builder.Property(f => f.Drawing).HasMaxLength(DocService.MaxDrawing);
            builder.Property(f => f.DoneByName).HasMaxLength(256);
            builder.Property(f => f.DoneById).HasMaxLength(450);

            // Removed by DocService whenever its file is (nothing cascades)
            builder.HasOne(f => f.Doc)
                .WithMany()
                .HasForeignKey(f => f.DocId);

            builder.HasIndex(f => f.DocId);
        }
    }
}
