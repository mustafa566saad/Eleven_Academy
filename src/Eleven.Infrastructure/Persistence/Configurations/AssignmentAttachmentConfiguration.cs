using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class AssignmentAttachmentConfiguration : IEntityTypeConfiguration<AssignmentAttachment>
{
    public void Configure(EntityTypeBuilder<AssignmentAttachment> builder)
    {
        builder.ToTable("AssignmentAttachments");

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

        builder.HasIndex(att => att.AssignmentId);
        builder.HasIndex(att => att.IsDeleted);

        builder.HasOne(att => att.Assignment)
            .WithMany(a => a.Attachments)
            .HasForeignKey(att => att.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
