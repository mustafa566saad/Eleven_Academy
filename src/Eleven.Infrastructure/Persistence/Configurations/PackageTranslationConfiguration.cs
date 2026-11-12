using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class PackageTranslationConfiguration : IEntityTypeConfiguration<PackageTranslation>
{
    public void Configure(EntityTypeBuilder<PackageTranslation> builder)
    {
        builder.ToTable("PackageTranslations");

        builder.HasKey(pt => pt.Id);

        builder.Property(pt => pt.LanguageCode)
            .HasMaxLength(10)
            .IsRequired();

        builder.Property(pt => pt.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(pt => pt.Description)
            .HasMaxLength(4000)
            .IsRequired();

        // Foreign key index
        builder.HasIndex(pt => pt.PackageId);

        // Unique index: unique (PackageId, LanguageCode)
        builder.HasIndex(pt => new { pt.PackageId, pt.LanguageCode })
            .IsUnique();
    }
}

