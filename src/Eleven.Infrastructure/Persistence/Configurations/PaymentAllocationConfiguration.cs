using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> builder)
    {
        builder.ToTable("PaymentAllocations");

        builder.HasKey(pa => pa.Id);

        builder.Property(pa => pa.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        // Foreign keys with Restrict
        builder.HasOne(pa => pa.Payment)
            .WithMany(p => p.Allocations)
            .HasForeignKey(pa => pa.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(pa => pa.Installment)
            .WithMany(i => i.Allocations)
            .HasForeignKey(pa => pa.InstallmentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Indexes: every FK
        builder.HasIndex(pa => pa.PaymentId);
        builder.HasIndex(pa => pa.InstallmentId);
    }
}

