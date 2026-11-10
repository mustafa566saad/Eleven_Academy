using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> builder)
    {
        builder.ToTable("Courses");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Slug)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(c => c.ThumbnailKey)
            .HasMaxLength(500);

        builder.Property(c => c.DisplayOrder)
            .IsRequired();

        builder.Property(c => c.IsPublished)
            .IsRequired();

        builder.Property(c => c.CreatedBy)
            .HasMaxLength(256);

        builder.Property(c => c.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(c => c.IsDeleted)
            .IsRequired();

        // Unique filtered index on slug
        builder.HasIndex(c => c.Slug)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        // Indexes for sorting/filtering
        builder.HasIndex(c => new { c.IsPublished, c.DisplayOrder });
        builder.HasIndex(c => c.IsDeleted);

        builder.HasMany(c => c.Translations)
            .WithOne(t => t.Course)
            .HasForeignKey(t => t.CourseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.Instructors)
            .WithOne(ci => ci.Course)
            .HasForeignKey(ci => ci.CourseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.Cohorts)
            .WithOne(co => co.Course)
            .HasForeignKey(co => co.CourseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

