using System.Text.Json;
using Eleven.Domain.Entities;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
{
    public void Configure(EntityTypeBuilder<Enrollment> builder)
    {
        builder.ToTable("Enrollments");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.Status)
            .IsRequired();

        builder.Property(e => e.SnapshotPriceData)
            .HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => JsonSerializer.Deserialize<SnapshotPriceData>(v, (JsonSerializerOptions?)null)!)
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(e => e.EnrolledAt)
            .IsRequired();

        builder.Property(e => e.CancelledAt);

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.Property(e => e.IsDeleted)
            .IsRequired();

        builder.Property(e => e.CreatedBy)
            .HasMaxLength(256);

        builder.Property(e => e.UpdatedBy)
            .HasMaxLength(256);

        // Foreign keys with Restrict
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(e => e.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Cohort)
            .WithMany()
            .HasForeignKey(e => e.CohortId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Plan)
            .WithMany()
            .HasForeignKey(e => e.PlanId)
            .OnDelete(DeleteBehavior.Restrict);

        // Indexes: every FK + reporting filters
        builder.HasOne<Enrollment>().WithMany().HasForeignKey(x => x.BillingEnrollmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => e.StudentId);
        builder.HasIndex(e => e.CohortId);
        builder.HasIndex(e => e.PlanId);
        builder.HasIndex(e => e.IsDeleted);
        builder.HasIndex(e => e.Status);
        builder.HasIndex(e => e.EnrolledAt);

        // Unique Enrollment (StudentId, CohortId) filtered to IsDeleted = 0 AND Status in (Active, Suspended)
        // using enum's integer values: Active = 0, Suspended = 1
        builder.HasIndex(e => new { e.StudentId, e.CohortId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0 AND [Status] IN (0, 1)");
    }
}
