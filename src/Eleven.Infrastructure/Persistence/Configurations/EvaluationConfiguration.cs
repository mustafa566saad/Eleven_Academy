using Eleven.Domain.Entities;
using Eleven.Domain.Evaluations;
using Eleven.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public sealed class EvaluationConfiguration : IEntityTypeConfiguration<Evaluation>
{
    public void Configure(EntityTypeBuilder<Evaluation> builder)
    {
        builder.ToTable("Evaluations");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.EvaluatorUserId)
            .HasMaxLength(256)
            .IsRequired();

        builder.Property(x => x.EvaluationDate)
            .IsRequired();

        builder.Property(x => x.Comments)
            .HasMaxLength(EvaluationRules.MaxCommentsLength);

        builder.Property(x => x.IsVisible)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.Property(x => x.CreatedBy)
            .HasMaxLength(256);

        builder.Property(x => x.UpdatedBy)
            .HasMaxLength(256);

        builder.HasIndex(x => new { x.StudentId, x.IsVisible, x.EvaluationDate });
        builder.HasIndex(x => new { x.CohortId, x.StudentId });
        builder.HasIndex(x => x.RubricId);
        builder.HasIndex(x => x.IsDeleted);

        builder.HasOne(x => x.Cohort)
            .WithMany()
            .HasForeignKey(x => x.CohortId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Rubric)
            .WithMany()
            .HasForeignKey(x => x.RubricId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
