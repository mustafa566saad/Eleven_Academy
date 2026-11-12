using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class PackageConfiguration : IEntityTypeConfiguration<Package>
{
    public void Configure(EntityTypeBuilder<Package> builder)
    {
        builder.ToTable("Packages");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Slug)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(p => p.ThumbnailStorageKey)
            .HasMaxLength(500);

        builder.Property(p => p.Price)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(p => p.IsActive)
            .IsRequired();

        builder.Property(p => p.DisplayOrder)
            .IsRequired();

        builder.Property(p => p.CreatedBy)
            .HasMaxLength(256);

        builder.Property(p => p.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(p => p.IsDeleted)
            .IsRequired();

        builder.HasIndex(p => p.Slug)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.HasIndex(p => new { p.IsActive, p.DisplayOrder });
        builder.HasIndex(p => p.IsDeleted);

        builder.HasMany(p => p.Translations)
            .WithOne(t => t.Package)
            .HasForeignKey(t => t.PackageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(p => p.Courses)
            .WithOne(pc => pc.Package)
            .HasForeignKey(pc => pc.PackageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

