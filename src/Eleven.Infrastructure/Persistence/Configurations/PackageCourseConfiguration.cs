using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class PackageCourseConfiguration : IEntityTypeConfiguration<PackageCourse>
{
    public void Configure(EntityTypeBuilder<PackageCourse> builder)
    {
        builder.ToTable("PackageCourses");

        builder.HasKey(pc => new { pc.PackageId, pc.CourseId });

        builder.Property(pc => pc.DisplayOrder)
            .IsRequired();

        // Foreign key indexes
        builder.HasIndex(pc => pc.PackageId);
        builder.HasIndex(pc => pc.CourseId);

        // Unique index: unique (PackageId, CourseId)
        builder.HasIndex(pc => new { pc.PackageId, pc.CourseId })
            .IsUnique();

        builder.HasOne(pc => pc.Package)
            .WithMany(p => p.Courses)
            .HasForeignKey(pc => pc.PackageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pc => pc.Course)
            .WithMany()
            .HasForeignKey(pc => pc.CourseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

