using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class SubmissionAttachmentConfiguration : IEntityTypeConfiguration<SubmissionAttachment>
{
    public void Configure(EntityTypeBuilder<SubmissionAttachment> builder)
    {
        builder.ToTable("SubmissionAttachments");

        builder.HasKey(att => att.Id);

        builder.Property(att => att.FileKey)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(att => att.OriginalFileName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(att => att.SizeBytes)
            .IsRequired();

        builder.Property(att => att.IsDeleted)
            .IsRequired();

        builder.HasIndex(att => att.FileKey)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.HasIndex(att => att.SubmissionId);
        builder.HasIndex(att => att.IsDeleted);

        builder.HasOne(att => att.Submission)
            .WithMany(s => s.Attachments)
            .HasForeignKey(att => att.SubmissionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
