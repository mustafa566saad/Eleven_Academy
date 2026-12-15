using Eleven.Domain.Common;
using Eleven.Domain.Admissions;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Persistence;

public class ElevenDbContext(DbContextOptions<ElevenDbContext> options) : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{

    public DbSet<EnrollmentRequest> EnrollmentRequests => Set<EnrollmentRequest>();
    public DbSet<RequestSeat> RequestSeats => Set<RequestSeat>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<SiteSetting> SiteSettings => Set<SiteSetting>();
    public DbSet<SiteSettingTranslation> SiteSettingTranslations => Set<SiteSettingTranslation>();
    public DbSet<Gallery> Galleries => Set<Gallery>();
    public DbSet<Testimonial> Testimonials => Set<Testimonial>();
    public DbSet<TestimonialTranslation> TestimonialTranslations => Set<TestimonialTranslation>();
    public DbSet<FaqItem> FaqItems => Set<FaqItem>();
    public DbSet<FaqItemTranslation> FaqItemTranslations => Set<FaqItemTranslation>();
    public DbSet<Instructor> Instructors => Set<Instructor>();
    public DbSet<InstructorTranslation> InstructorTranslations => Set<InstructorTranslation>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseTranslation> CourseTranslations => Set<CourseTranslation>();
    public DbSet<CourseInstructor> CourseInstructors => Set<CourseInstructor>();
    public DbSet<Cohort> Cohorts => Set<Cohort>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Recording> Recordings => Set<Recording>();
    public DbSet<PricingPlan> PricingPlans => Set<PricingPlan>();
    public DbSet<Package> Packages => Set<Package>();
    public DbSet<PackageTranslation> PackageTranslations => Set<PackageTranslation>();
    public DbSet<PackageCourse> PackageCourses => Set<PackageCourse>();
    public DbSet<Discount> Discounts => Set<Discount>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Installment> Installments => Set<Installment>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<DiscountRedemption> DiscountRedemptions => Set<DiscountRedemption>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<AssignmentAttachment> AssignmentAttachments => Set<AssignmentAttachment>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<SubmissionAttachment> SubmissionAttachments => Set<SubmissionAttachment>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<EvaluationRubric> EvaluationRubrics => Set<EvaluationRubric>();
    public DbSet<EvaluationCriterion> EvaluationCriteria => Set<EvaluationCriterion>();
    public DbSet<EvaluationCriterionTranslation> EvaluationCriterionTranslations => Set<EvaluationCriterionTranslation>();
    public DbSet<Evaluation> Evaluations => Set<Evaluation>();
    public DbSet<EvaluationScore> EvaluationScores => Set<EvaluationScore>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Rename default Identity tables to clean names
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("UserRoles");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("RoleClaims");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens");

        // Apply custom configurations
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ElevenDbContext).Assembly);

        // Configure global soft delete query filter for all ISoftDeletable entities
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .HasQueryFilter(ConvertFilterExpression<ISoftDeletable>(e => !e.IsDeleted, entityType.ClrType));
            }
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var entry in ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }

        foreach (var entry in ChangeTracker.Entries<ISoftDeletable>())
        {
            if (entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                entry.Entity.IsDeleted = true;
                entry.Entity.DeletedAt = now;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }

    private static System.Linq.Expressions.LambdaExpression ConvertFilterExpression<TInterface>(
        System.Linq.Expressions.Expression<Func<TInterface, bool>> filterExpression,
        Type entityType)
    {
        var parameter = System.Linq.Expressions.Expression.Parameter(entityType);
        var body = Microsoft.EntityFrameworkCore.Query.ReplacingExpressionVisitor.Replace(
            filterExpression.Parameters.Single(),
            parameter,
            filterExpression.Body);
        return System.Linq.Expressions.Expression.Lambda(body, parameter);
    }
}
