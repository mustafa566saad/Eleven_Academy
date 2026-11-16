using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class AssignmentConfiguration : IEntityTypeConfiguration<Assignment>
{
    public void Configure(EntityTypeBuilder<Assignment> builder)
    {
        builder.ToTable("Assignments");

        builder.HasKey(a => a.Id);

        builder.Property(a => a.Title)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(a => a.Description)
            .HasMaxLength(4000)
            .IsRequired();

        builder.Property(a => a.DueDate)
            .IsRequired();

        builder.Property(a => a.MaxScore)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(a => a.LatePolicy)
            .IsRequired();

        builder.Property(a => a.PenaltyPercentPerDay)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(a => a.MaxPenaltyPercent)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(a => a.MaxAttempts);

        builder.Property(a => a.CreatedBy)
            .HasMaxLength(256);

        builder.Property(a => a.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(a => a.IsDeleted)
            .IsRequired();

        builder.HasIndex(a => new { a.CohortId, a.DueDate });
        builder.HasIndex(a => a.IsDeleted);

        builder.HasOne(a => a.Cohort)
            .WithMany()
            .HasForeignKey(a => a.CohortId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Attachments)
            .WithOne(att => att.Assignment)
            .HasForeignKey(att => att.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Submissions)
            .WithOne(s => s.Assignment)
            .HasForeignKey(s => s.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
