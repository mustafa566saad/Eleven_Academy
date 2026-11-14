using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Eleven.Api.IntegrationTests.Enrollments;

public class EnrollmentSchemaIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact]
    public async Task Migration_AppliesSuccessfully_AndM5TablesExist()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var tableNames = await db.Database
            .SqlQueryRaw<string>("SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'")
            .ToListAsync();

        tableNames.Should().Contain("Enrollments");
        tableNames.Should().Contain("Installments");
        tableNames.Should().Contain("Payments");
        tableNames.Should().Contain("PaymentAllocations");
        tableNames.Should().Contain("DiscountRedemptions");
    }

    [Fact]
    public async Task Enrollment_UniqueStudentCohortActiveConstraint_EnforcesSingleActiveEnrollment()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"student_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"course_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}");

        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Type = PricingPlanType.Full,
            Price = 1200m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        // 1. First active enrollment succeeds
        var enrollment1 = await EnrollmentTestData.SeedEnrollmentAsync(
            db, student.Id, cohort.Id, plan.Id, EnrollmentStatus.Active);
        enrollment1.Id.Should().NotBeEmpty();

        // 2. Second active enrollment for same student and cohort is blocked by unique filtered index
        var duplicateEnrollment = new Enrollment
        {
            Id = Guid.NewGuid(),
            StudentId = student.Id,
            CohortId = cohort.Id,
            PlanId = plan.Id,
            Status = EnrollmentStatus.Active,
            SnapshotPriceData = enrollment1.SnapshotPriceData,
            EnrolledAt = DateTimeOffset.UtcNow
        };
        db.Enrollments.Add(duplicateEnrollment);

        var act = async () => await db.SaveChangesAsync();
        await act.Should().ThrowAsync<DbUpdateException>();

        // Detach duplicate entity so db context is clean
        db.Entry(duplicateEnrollment).State = EntityState.Detached;

        // 3. Cancelling the first enrollment frees the active slot
        enrollment1.Status = EnrollmentStatus.Cancelled;
        enrollment1.CancelledAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        // 4. A new active enrollment for the same student and cohort is now allowed
        var enrollment3 = await EnrollmentTestData.SeedEnrollmentAsync(
            db, student.Id, cohort.Id, plan.Id, EnrollmentStatus.Active);
        enrollment3.Id.Should().NotBeEmpty();
    }

    [Fact]
    public async Task DbSeeder_GraceDaysSeeding_IsIdempotent()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();

        // Run seed twice
        await DbSeeder.SeedAsync(sp);
        await DbSeeder.SeedAsync(sp);

        var graceDaysSettings = await db.SiteSettings
            .Where(s => s.Key == "GraceDays")
            .ToListAsync();

        graceDaysSettings.Should().ContainSingle();
        graceDaysSettings[0].Value.Should().Be("3");
        graceDaysSettings[0].ValueType.Should().Be("Number");
        graceDaysSettings[0].IsPublic.Should().BeFalse();
    }

    [Fact]
    public void Startup_UnknownAcademyTimeZone_FailsHostStartup()
    {
        using var invalidTzFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Academy:TimeZone"] = "NonExistent_TimeZone_12345"
                });
            });
        });

        var act = () => invalidTzFactory.CreateClient();
        act.Should().Throw<Exception>()
            .Where(ex => ex is OptionsValidationException ||
                         ex.InnerException is OptionsValidationException ||
                         ex.Message.Contains("Academy:TimeZone") ||
                         (ex.InnerException != null && ex.InnerException.Message.Contains("Academy:TimeZone")));
    }
}
