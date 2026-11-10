using Eleven.Domain.Entities;
using Eleven.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class InstructorConfiguration : IEntityTypeConfiguration<Instructor>
{
    public void Configure(EntityTypeBuilder<Instructor> builder)
    {
        builder.ToTable("Instructors");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.PhotoKey)
            .HasMaxLength(500);

        builder.Property(i => i.DisplayOrder)
            .IsRequired();

        builder.Property(i => i.IsActive)
            .IsRequired();

        builder.Property(i => i.CreatedAt)
            .IsRequired();

        builder.Property(i => i.CreatedBy)
            .HasMaxLength(256);

        builder.Property(i => i.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(i => i.IsDeleted)
            .IsRequired();

        // Indexes for sorting and filtering
        builder.HasIndex(i => i.DisplayOrder);
        builder.HasIndex(i => i.IsActive);
        builder.HasIndex(i => i.IsDeleted);
        builder.HasIndex(i => i.UserId);

        // Optional relationship to user identity account
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(i => i.UserId)
            .OnDelete(DeleteBehavior.SetNull)
            .IsRequired(false);

        // Dependent translations cascade delete with parent
        builder.HasMany(i => i.Translations)
            .WithOne(t => t.Instructor)
            .HasForeignKey(t => t.InstructorId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
