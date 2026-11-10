using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class CourseInstructorConfiguration : IEntityTypeConfiguration<CourseInstructor>
{
    public void Configure(EntityTypeBuilder<CourseInstructor> builder)
    {
        builder.ToTable("CourseInstructors");

        builder.HasKey(ci => new { ci.CourseId, ci.InstructorId });

        builder.Property(ci => ci.DisplayOrder)
            .IsRequired();

        builder.Property(ci => ci.IsPrimary)
            .IsRequired();

        builder.HasIndex(ci => ci.CourseId);
        builder.HasIndex(ci => ci.InstructorId);
        builder.HasIndex(ci => ci.DisplayOrder);

        builder.HasOne(ci => ci.Course)
            .WithMany(c => c.Instructors)
            .HasForeignKey(ci => ci.CourseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(ci => ci.Instructor)
            .WithMany()
            .HasForeignKey(ci => ci.InstructorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

