using Eleven.Domain.Admissions;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Eleven.Infrastructure.Persistence.Configurations;

public sealed class AdmissionsConfiguration :
    IEntityTypeConfiguration<EnrollmentRequest>, IEntityTypeConfiguration<RequestSeat>,
    IEntityTypeConfiguration<RequestReceipt>, IEntityTypeConfiguration<RequestEvent>,
    IEntityTypeConfiguration<DiscountTarget>, IEntityTypeConfiguration<DiscountStudent>,
    IEntityTypeConfiguration<AdmissionEmail>, IEntityTypeConfiguration<AdmissionOperation>
{
    public void Configure(EntityTypeBuilder<EnrollmentRequest> b)
    {
        b.Property(x => x.Number).UseIdentityColumn(10001);
        b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.ClientRequestId).HasMaxLength(100);
        b.Property(x => x.PayloadHash).HasMaxLength(64);
        b.HasIndex(x => new { x.StudentId, x.ClientRequestId }).IsUnique();
        b.HasIndex(x => new { x.Status, x.Deadline });
        b.HasIndex(x => new { x.WaitlistedAt, x.Number });
        b.HasIndex(x => x.CreatedAt);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Cohort>().WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PricingPlan>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Package>().WithMany().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Seats).WithOne(x => x.Request).HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.History).WithOne().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Receipts).WithOne().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Uses).WithOne().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<RequestSeat> b)
    {
        b.HasKey(x => new { x.RequestId, x.CohortId });
        b.HasIndex(x => new { x.StudentId, x.CohortId }).IsUnique().HasFilter("[Open] = 1");
        b.HasOne<Cohort>().WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Enrollment>().WithMany().HasForeignKey(x => x.EnrollmentId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<RequestReceipt> b)
    {
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.ClientRequestId).HasMaxLength(100);
        b.HasIndex(x => new { x.RequestId, x.ClientRequestId }).IsUnique();
        b.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReceivedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReturnedBy).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<RequestEvent> b)
    {
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.Actor).OnDelete(DeleteBehavior.Restrict);
        b.Property<long>("Sequence").UseIdentityColumn();
    }

    public void Configure(EntityTypeBuilder<DiscountTarget> b)
    {
        b.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Cohort>().WithMany().HasForeignKey(x => x.CohortId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Package>().WithMany().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PricingPlan>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<DiscountStudent> b)
    {
        b.HasKey(x => new { x.DiscountId, x.StudentId });
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<AdmissionEmail> b)
    {
        b.HasKey(x => x.NotificationId);
        b.HasOne(x => x.Notification).WithMany().HasForeignKey(x => x.NotificationId);
        b.HasIndex(x => new { x.SentAt, x.RetryAt });
    }

    public void Configure(EntityTypeBuilder<AdmissionOperation> b)
    {
        b.HasKey(x => new { x.ActorId, x.Key });
        b.Property(x => x.Key).HasMaxLength(160);
        b.Property(x => x.Hash).HasMaxLength(64);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
