using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class FaqItemTranslationConfiguration : IEntityTypeConfiguration<FaqItemTranslation>
{
    public void Configure(EntityTypeBuilder<FaqItemTranslation> builder)
    {
        builder.ToTable("FaqItemTranslations");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.LanguageCode)
            .HasMaxLength(10)
            .IsRequired();

        builder.Property(t => t.Question)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(t => t.Answer)
            .HasMaxLength(4000)
            .IsRequired();

        builder.HasIndex(t => new { t.FaqItemId, t.LanguageCode })
            .IsUnique();
    }
}
