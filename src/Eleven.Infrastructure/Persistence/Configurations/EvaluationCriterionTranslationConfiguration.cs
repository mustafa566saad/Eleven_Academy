using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public sealed class EvaluationCriterionTranslationConfiguration : IEntityTypeConfiguration<EvaluationCriterionTranslation>
{
    public void Configure(EntityTypeBuilder<EvaluationCriterionTranslation> builder)
    {
        builder.ToTable("EvaluationCriterionTranslations");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.LanguageCode)
            .HasMaxLength(10)
            .IsRequired();

        builder.Property(x => x.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(1000);

        builder.HasIndex(x => x.CriterionId);
        builder.HasIndex(x => new { x.CriterionId, x.LanguageCode })
            .IsUnique();

        builder.HasOne(x => x.Criterion)
            .WithMany(c => c.Translations)
            .HasForeignKey(x => x.CriterionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
