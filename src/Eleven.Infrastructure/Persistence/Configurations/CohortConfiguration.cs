using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class CohortConfiguration : IEntityTypeConfiguration<Cohort>
{
    public void Configure(EntityTypeBuilder<Cohort> builder)
    {
        builder.ToTable("Cohorts");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Code)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(c => c.StartDate)
            .IsRequired();

        builder.Property(c => c.EndDate)
            .IsRequired();

        builder.Property(c => c.Capacity);

        builder.Property(c => c.EnrolledCount)
            .IsRequired();

        builder.Property(c => c.Status)
            .IsRequired();

        builder.Property(c => c.Location)
            .HasMaxLength(200);

        builder.Property(c => c.Notes)
            .HasMaxLength(2000);

        builder.Property(c => c.CreatedBy)
            .HasMaxLength(256);

        builder.Property(c => c.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(c => c.IsDeleted)
            .IsRequired();

        builder.HasIndex(c => c.CourseId);
        builder.HasIndex(c => new { c.CourseId, c.Status });
        builder.HasIndex(c => c.Status);
        builder.HasIndex(c => c.IsDeleted);

        builder.HasOne(c => c.Course)
            .WithMany(co => co.Cohorts)
            .HasForeignKey(c => c.CourseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.Sessions)
            .WithOne(s => s.Cohort)
            .HasForeignKey(s => s.CohortId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

