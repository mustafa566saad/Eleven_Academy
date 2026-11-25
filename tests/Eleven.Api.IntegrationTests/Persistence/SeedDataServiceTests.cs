using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Eleven.Api.IntegrationTests.Persistence;

[Collection("IntegrationTests")]
public class SeedDataServiceTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact]
    public async Task SeedDemoDataAsync_WhenPasswordEmpty_ThrowsInvalidOperationException()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        var service = new SeedDataService(
            db,
            userManager,
            Options.Create(new SeedOptions { DemoDataEnabled = true, DemoUserPassword = "" }),
            clock);

        var act = () => service.SeedDemoDataAsync();
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Seeding:DemoUserPassword*");
    }

    [Fact]
    public async Task SeedDemoDataAsync_CreatesCompleteDemoDataset_AndIsIdempotentOnSecondRun()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();

        var service = new SeedDataService(
            db,
            userManager,
            Options.Create(new SeedOptions { DemoDataEnabled = true, DemoUserPassword = "Demo!Passw0rd#2026" }),
            clock);

        // First run
        await service.SeedDemoDataAsync();

        var course = await db.Courses.AsNoTracking()
            .SingleAsync(c => c.Slug == SeedDataService.DemoCourseSlug);
        course.IsPublished.Should().BeTrue();

        var cohort = await db.Cohorts.AsNoTracking()
            .SingleAsync(c => c.CourseId == course.Id && c.Code == SeedDataService.DemoCohortCode);
        cohort.Status.Should().Be(CohortStatus.Open);
        cohort.EnrolledCount.Should().Be(2);

        var planCount = await db.PricingPlans.CountAsync(p => p.CourseId == course.Id);
        var sessionCount = await db.Sessions.CountAsync(s => s.CohortId == cohort.Id);
        var enrollmentCount = await db.Enrollments.CountAsync(e => e.CohortId == cohort.Id && e.Status == EnrollmentStatus.Active);
        var installmentCount = await db.Installments.CountAsync(i => i.Enrollment.CohortId == cohort.Id);

        planCount.Should().Be(1);
        sessionCount.Should().Be(2);
        enrollmentCount.Should().Be(2);
        installmentCount.Should().Be(6);

        // Second run must be 100% idempotent
        await service.SeedDemoDataAsync();

        (await db.Courses.CountAsync(c => c.Slug == SeedDataService.DemoCourseSlug)).Should().Be(1);
        (await db.Cohorts.CountAsync(c => c.Code == SeedDataService.DemoCohortCode)).Should().Be(1);
        (await db.PricingPlans.CountAsync(p => p.CourseId == course.Id)).Should().Be(1);
        (await db.Sessions.CountAsync(s => s.CohortId == cohort.Id)).Should().Be(2);
        (await db.Enrollments.CountAsync(e => e.CohortId == cohort.Id)).Should().Be(2);
        (await db.Installments.CountAsync(i => i.Enrollment.CohortId == cohort.Id)).Should().Be(6);

        var cohortAfter = await db.Cohorts.AsNoTracking().SingleAsync(c => c.Id == cohort.Id);
        cohortAfter.EnrolledCount.Should().Be(2);
    }
}
