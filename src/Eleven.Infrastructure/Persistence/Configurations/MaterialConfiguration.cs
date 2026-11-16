using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class MaterialConfiguration : IEntityTypeConfiguration<Material>
{
    public void Configure(EntityTypeBuilder<Material> builder)
    {
        builder.ToTable("Materials");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.Title)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(m => m.Description)
            .HasMaxLength(2000);

        builder.Property(m => m.Type)
            .IsRequired();

        builder.Property(m => m.FileKey)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(m => m.OriginalFileName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(m => m.SizeBytes)
            .IsRequired();

        builder.Property(m => m.DisplayOrder)
            .IsRequired();

        builder.Property(m => m.UploadedBy)
            .HasMaxLength(256);

        builder.Property(m => m.CreatedBy)
            .HasMaxLength(256);

        builder.Property(m => m.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(m => m.IsDeleted)
            .IsRequired();

        builder.HasIndex(m => m.FileKey)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.HasIndex(m => new { m.CohortId, m.DisplayOrder });
        builder.HasIndex(m => m.IsDeleted);

        builder.HasOne(m => m.Cohort)
            .WithMany()
            .HasForeignKey(m => m.CohortId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
