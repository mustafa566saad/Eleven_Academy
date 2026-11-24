using Eleven.Domain.Entities;
using Eleven.Domain.Evaluations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public sealed class EvaluationScoreConfiguration : IEntityTypeConfiguration<EvaluationScore>
{
    public void Configure(EntityTypeBuilder<EvaluationScore> builder)
    {
        builder.ToTable("EvaluationScores");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Score)
            .HasPrecision(5, 2)
            .IsRequired();

        builder.Property(x => x.Comment)
            .HasMaxLength(EvaluationRules.MaxScoreCommentLength);

        builder.HasIndex(x => new { x.EvaluationId, x.CriterionId })
            .IsUnique();
        builder.HasIndex(x => x.CriterionId);

        builder.HasOne(x => x.Evaluation)
            .WithMany(e => e.Scores)
            .HasForeignKey(x => x.EvaluationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Criterion)
            .WithMany()
            .HasForeignKey(x => x.CriterionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
