using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class DiscountConfiguration : IEntityTypeConfiguration<Discount>
{
    public void Configure(EntityTypeBuilder<Discount> builder)
    {
        builder.ToTable("Discounts");

        builder.HasKey(d => d.Id);
        builder.Property(x => x.MaxDiscountAmount).HasPrecision(18, 2);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.NormalizedCode).HasMaxLength(50).HasComputedColumnSql("UPPER(LTRIM(RTRIM([Code])))", stored: true);
        builder.HasIndex(x => x.NormalizedCode).IsUnique().HasFilter("[IsDeleted] = 0 AND [Code] IS NOT NULL");
        builder.HasIndex(x => new { x.Scope, x.Type });
        builder.HasIndex(x => x.CreatedAt);
        builder.HasMany(x => x.Targets).WithOne().HasForeignKey(x => x.DiscountId);
        builder.HasMany(x => x.Students).WithOne().HasForeignKey(x => x.DiscountId);

        builder.Property(d => d.Code)
            .HasMaxLength(50);

        builder.Property(d => d.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(d => d.Type)
            .IsRequired();

        builder.Property(d => d.Value)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(d => d.Scope)
            .IsRequired();

        builder.Property(d => d.ScopeEntityId);

        builder.Property(d => d.GlobalLimit);

        builder.Property(d => d.UsageCount)
            .IsRequired();

        builder.Property(d => d.PerUserLimit);

        builder.Property(d => d.IsActive)
            .IsRequired();

        builder.Property(d => d.Stacking)
            .IsRequired();

        builder.Property(d => d.CreatedBy)
            .HasMaxLength(256);

        builder.Property(d => d.UpdatedBy)
            .HasMaxLength(256);

        builder.Property(d => d.IsDeleted)
            .IsRequired();

        // Foreign key index (every FK)
        builder.HasIndex(d => d.ScopeEntityId);

        // Unique Discount.Code filtered by IsDeleted = 0 and Code IS NOT NULL
        builder.HasIndex(d => d.Code)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0 AND [Code] IS NOT NULL");

        // Discount (IsActive, StartsAt, EndsAt)
        builder.HasIndex(d => new { d.IsActive, d.StartsAt, d.EndsAt });

        builder.HasIndex(d => d.IsDeleted);
    }
}
