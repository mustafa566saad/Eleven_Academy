using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class SiteSettingTranslationConfiguration : IEntityTypeConfiguration<SiteSettingTranslation>
{
    public void Configure(EntityTypeBuilder<SiteSettingTranslation> builder)
    {
        builder.ToTable("SiteSettingTranslations");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.LanguageCode)
            .HasMaxLength(10)
            .IsRequired();

        builder.Property(t => t.Value)
            .IsRequired();

        // Unique index on (SiteSettingId, LanguageCode)
        builder.HasIndex(t => new { t.SiteSettingId, t.LanguageCode })
            .IsUnique();
    }
}

