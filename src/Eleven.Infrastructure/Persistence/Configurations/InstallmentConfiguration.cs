using Eleven.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public class InstallmentConfiguration : IEntityTypeConfiguration<Installment>
{
    public void Configure(EntityTypeBuilder<Installment> builder)
    {
        builder.ToTable("Installments");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.Sequence)
            .IsRequired();

        builder.Property(i => i.DueDate)
            .IsRequired();

        builder.Property(i => i.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(i => i.PaidAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(i => i.Status)
            .IsRequired();

        builder.Property(i => i.RowVersion)
            .IsRowVersion();

        // Foreign key with Restrict
        builder.HasOne(i => i.Enrollment)
            .WithMany(e => e.Installments)
            .HasForeignKey(i => i.EnrollmentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Indexes: every FK; Installment (EnrollmentId, DueDate) and (Status, DueDate)
        builder.HasIndex(i => i.EnrollmentId);
        builder.HasIndex(i => new { i.EnrollmentId, i.DueDate });
        builder.HasIndex(i => new { i.Status, i.DueDate });
    }
}

