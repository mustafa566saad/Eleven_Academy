using Eleven.Domain.Entities;
using Eleven.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class SubmissionConfiguration : IEntityTypeConfiguration<Submission>
{
    public void Configure(EntityTypeBuilder<Submission> builder)
    {
        builder.ToTable("Submissions");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.StudentId)
            .IsRequired();

        builder.Property(s => s.AttemptNumber)
            .IsRequired();

        builder.Property(s => s.Status)
            .IsRequired();

        builder.Property(s => s.ResponseText)
            .HasMaxLength(4000);

        builder.Property(s => s.SubmittedAt);

        builder.Property(s => s.IsLate)
            .IsRequired();

        builder.Property(s => s.Score)
            .HasPrecision(18, 2);

        builder.Property(s => s.PenaltyPercent)
            .HasPrecision(18, 2);

        builder.Property(s => s.FinalScore)
            .HasPrecision(18, 2);

        builder.Property(s => s.Feedback)
            .HasMaxLength(4000);

        builder.Property(s => s.GradedAt);

        builder.Property(s => s.GradedBy)
            .HasMaxLength(256);

        builder.Property(s => s.RowVersion)
            .IsRowVersion();

        builder.Property(s => s.CreatedBy)
            .HasMaxLength(256);

        builder.Property(s => s.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(s => s.IsDeleted)
            .IsRequired();

        builder.HasIndex(s => new { s.AssignmentId, s.StudentId, s.AttemptNumber })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.HasIndex(s => new { s.AssignmentId, s.StudentId });
        builder.HasIndex(s => new { s.AssignmentId, s.SubmittedAt });
        builder.HasIndex(s => s.StudentId);
        builder.HasIndex(s => s.IsDeleted);

        builder.HasOne(s => s.Assignment)
            .WithMany(a => a.Submissions)
            .HasForeignKey(s => s.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(s => s.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.Attachments)
            .WithOne(att => att.Submission)
            .HasForeignKey(att => att.SubmissionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
