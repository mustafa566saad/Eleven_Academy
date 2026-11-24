using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public sealed class EvaluationCriterionConfiguration : IEntityTypeConfiguration<EvaluationCriterion>
{
    public void Configure(EntityTypeBuilder<EvaluationCriterion> builder)
    {
        builder.ToTable("EvaluationCriteria");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.MaxScore)
            .HasPrecision(5, 2)
            .IsRequired();

        builder.Property(x => x.IsActive)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(x => x.DisplayOrder)
            .IsRequired();

        builder.Property(x => x.CreatedBy)
            .HasMaxLength(256);

        builder.Property(x => x.UpdatedBy)
            .HasMaxLength(256);

        builder.HasIndex(x => new { x.RubricId, x.DisplayOrder });
        builder.HasIndex(x => x.RubricId);
        builder.HasIndex(x => x.IsDeleted);

        builder.HasOne(x => x.Rubric)
            .WithMany(r => r.Criteria)
            .HasForeignKey(x => x.RubricId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
