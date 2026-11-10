using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class InstructorTranslationConfiguration : IEntityTypeConfiguration<InstructorTranslation>
{
    public void Configure(EntityTypeBuilder<InstructorTranslation> builder)
    {
        builder.ToTable("InstructorTranslations");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.LanguageCode)
            .HasMaxLength(10)
            .IsRequired();

        builder.Property(t => t.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(t => t.Bio)
            .HasMaxLength(4000);

        builder.Property(t => t.Specialization)
            .HasMaxLength(200);

        builder.HasIndex(t => t.InstructorId);

        builder.HasIndex(t => new { t.InstructorId, t.LanguageCode })
            .IsUnique();
    }
}
