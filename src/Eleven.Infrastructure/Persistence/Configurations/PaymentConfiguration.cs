using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(p => p.Method)
            .IsRequired();

        builder.Property(p => p.Status)
            .IsRequired();

        builder.Property(p => p.ReceivedAt)
            .IsRequired();

        builder.Property(p => p.ReceivedBy)
            .HasMaxLength(256);

        builder.Property(p => p.Notes)
            .HasMaxLength(2000);

        builder.Property(p => p.ClientRequestId)
            .HasMaxLength(100);

        builder.Property(p => p.RefundedBy)
            .HasMaxLength(256);

        builder.Property(p => p.RefundReason)
            .HasMaxLength(500);

        builder.Property(p => p.GatewayName)
            .HasMaxLength(100);

        builder.Property(p => p.GatewayTransactionId)
            .HasMaxLength(200);

        builder.Property(p => p.GatewayStatus)
            .HasMaxLength(100);

        // Foreign key with Restrict
        builder.HasOne(p => p.Enrollment)
            .WithMany(e => e.Payments)
            .HasForeignKey(p => p.EnrollmentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Indexes: every FK; Payment (EnrollmentId), (ReceivedAt), (Status, ReceivedAt), unique (EnrollmentId, ClientRequestId) filtered
        builder.HasIndex(p => p.EnrollmentId);
        builder.HasIndex(p => p.ReceivedAt);
        builder.HasIndex(p => new { p.Status, p.ReceivedAt });
        builder.HasIndex(p => new { p.EnrollmentId, p.ClientRequestId })
            .IsUnique()
            .HasFilter("[ClientRequestId] IS NOT NULL");
    }
}

