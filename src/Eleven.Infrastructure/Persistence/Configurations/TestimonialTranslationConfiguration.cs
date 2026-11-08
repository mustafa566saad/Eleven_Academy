using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class TestimonialTranslationConfiguration : IEntityTypeConfiguration<TestimonialTranslation>
{
    public void Configure(EntityTypeBuilder<TestimonialTranslation> builder)
    {
        builder.ToTable("TestimonialTranslations");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.LanguageCode)
            .HasMaxLength(10)
            .IsRequired();

        builder.Property(t => t.Content)
            .HasMaxLength(2000)
            .IsRequired();

        builder.Property(t => t.AuthorTitle)
            .HasMaxLength(200);

        builder.HasIndex(t => new { t.TestimonialId, t.LanguageCode })
            .IsUnique();
    }
}
