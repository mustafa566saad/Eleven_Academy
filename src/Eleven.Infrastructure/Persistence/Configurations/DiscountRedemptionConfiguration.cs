using Eleven.Domain.Entities;
using Eleven.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class DiscountRedemptionConfiguration : IEntityTypeConfiguration<DiscountRedemption>
{
    public void Configure(EntityTypeBuilder<DiscountRedemption> builder)
    {
        builder.ToTable("DiscountRedemptions");

        builder.HasKey(dr => dr.Id);
        builder.Property(x => x.Savings).HasPrecision(18, 2);
        builder.Property(x => x.Code).HasMaxLength(50);
        builder.HasIndex(x => new { x.RequestId, x.DiscountId }).IsUnique().HasFilter("[RequestId] IS NOT NULL");
        builder.HasIndex(x => new { x.DiscountId, x.Status, x.ReservedUntil });
        builder.HasIndex(x => x.RedeemedAt);
        builder.HasIndex(x => x.Code);

        builder.Property(dr => dr.RedeemedAt)
            .IsRequired();

        // Foreign keys with Restrict
        builder.HasOne(dr => dr.Discount)
            .WithMany()
            .HasForeignKey(dr => dr.DiscountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(dr => dr.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(dr => dr.Enrollment)
            .WithMany(e => e.DiscountRedemptions)
            .HasForeignKey(dr => dr.EnrollmentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Indexes: every FK; DiscountRedemption (DiscountId), (DiscountId, StudentId), unique (EnrollmentId, DiscountId)
        builder.HasIndex(dr => dr.DiscountId);
        builder.HasIndex(dr => dr.StudentId);
        builder.HasIndex(dr => dr.EnrollmentId);
        builder.HasIndex(dr => new { dr.DiscountId, dr.StudentId });
        builder.HasIndex(dr => new { dr.EnrollmentId, dr.DiscountId })
            .IsUnique();
    }
}
