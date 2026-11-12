using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class PricingPlanConfiguration : IEntityTypeConfiguration<PricingPlan>
{
    public void Configure(EntityTypeBuilder<PricingPlan> builder)
    {
        builder.ToTable("PricingPlans");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(p => p.Type)
            .IsRequired();

        builder.Property(p => p.Price)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(p => p.DiscountedPrice)
            .HasPrecision(18, 2);

        builder.Property(p => p.InstallmentsCount)
            .IsRequired();

        builder.Property(p => p.InstallmentAmount)
            .HasPrecision(18, 2);

        builder.Property(p => p.DueDayOfMonth);

        builder.Property(p => p.IsActive)
            .IsRequired();

        builder.Property(p => p.CreatedBy)
            .HasMaxLength(256);

        builder.Property(p => p.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(p => p.IsDeleted)
            .IsRequired();

        builder.HasIndex(p => p.CourseId);
        builder.HasIndex(p => new { p.CourseId, p.IsActive });
        builder.HasIndex(p => p.IsDeleted);

        builder.HasOne(p => p.Course)
            .WithMany()
            .HasForeignKey(p => p.CourseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

