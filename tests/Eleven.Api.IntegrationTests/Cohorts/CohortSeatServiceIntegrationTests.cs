using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eleven.Api.IntegrationTests.Cohorts;

public class CohortSeatServiceIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task FillToCapacity_ThenFailsWithAtCapacity()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var seatService = scope.ServiceProvider.GetRequiredService<ICohortSeatService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"seat-fill-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"SEAT-FILL-{Guid.NewGuid():N}"[..12],
            enrolledCount: 0,
            status: CohortStatus.Open,
            capacity: 2);

        // 1st seat -> Success
        var res1 = await seatService.ReserveSeatAsync(cohort.Id);
        res1.IsSuccess.Should().BeTrue();

        // 2nd seat -> Success
        var res2 = await seatService.ReserveSeatAsync(cohort.Id);
        res2.IsSuccess.Should().BeTrue();

        // 3rd seat -> Fails with Cohort.AtCapacity
        var res3 = await seatService.ReserveSeatAsync(cohort.Id);
        res3.IsSuccess.Should().BeFalse();
        res3.Error.Code.Should().Be("Cohort.AtCapacity");

        // Verify database state: exactly 2
        var currentEnrolled = await db.Cohorts
            .Where(c => c.Id == cohort.Id)
            .Select(c => c.EnrolledCount)
            .SingleAsync();
        currentEnrolled.Should().Be(2);
    }

    [Fact]
    public async Task ParallelReserves_ExactlyMatchesCapacity_AndNoOversell()
    {
        using var setupScope = factory.Services.CreateScope();
        var setupDb = setupScope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        const int capacity = 5;
        const int totalAttempts = 20;

        var course = await CatalogTestData.SeedCourseAsync(setupDb, slug: $"seat-parallel-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(
            setupDb,
            course.Id,
            code: $"SEAT-PAR-{Guid.NewGuid():N}"[..12],
            enrolledCount: 0,
            status: CohortStatus.Open,
            capacity: capacity);

        var cohortId = cohort.Id;

        // Launch 20 concurrent reservation requests, each with its own DI scope & DbContext
        var tasks = Enumerable.Range(0, totalAttempts).Select(async _ =>
        {
            using var scope = factory.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<ICohortSeatService>();
            return await service.ReserveSeatAsync(cohortId);
        }).ToArray();

        var results = await Task.WhenAll(tasks);

        var successCount = results.Count(r => r.IsSuccess);
        var failureCount = results.Count(r => !r.IsSuccess);

        successCount.Should().Be(capacity, "exactly the configured capacity of seats should be reserved");
        failureCount.Should().Be(totalAttempts - capacity, "all requests beyond capacity must fail");

        foreach (var failure in results.Where(r => !r.IsSuccess))
        {
            failure.Error.Code.Should().Be("Cohort.AtCapacity");
        }

        // Verify in fresh DB scope that EnrolledCount is exactly capacity
        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var finalEnrolled = await verifyDb.Cohorts
            .Where(c => c.Id == cohortId)
            .Select(c => c.EnrolledCount)
            .SingleAsync();

        finalEnrolled.Should().Be(capacity);
    }

    [Fact]
    public async Task ReleaseThenReserve_WorksCorrectly()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var seatService = scope.ServiceProvider.GetRequiredService<ICohortSeatService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"seat-rel-res-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"SEAT-RR-{Guid.NewGuid():N}"[..12],
            enrolledCount: 2,
            status: CohortStatus.Open,
            capacity: 2);

        // At capacity -> fails
        var fullRes = await seatService.ReserveSeatAsync(cohort.Id);
        fullRes.IsSuccess.Should().BeFalse();
        fullRes.Error.Code.Should().Be("Cohort.AtCapacity");

        // Release 1 seat -> succeeds
        var releaseRes = await seatService.ReleaseSeatAsync(cohort.Id);
        releaseRes.IsSuccess.Should().BeTrue();

        var countAfterRelease = await db.Cohorts
            .Where(c => c.Id == cohort.Id)
            .Select(c => c.EnrolledCount)
            .SingleAsync();
        countAfterRelease.Should().Be(1);

        // Now reserve succeeds again
        var reserveAgainRes = await seatService.ReserveSeatAsync(cohort.Id);
        reserveAgainRes.IsSuccess.Should().BeTrue();

        var finalCount = await db.Cohorts
            .Where(c => c.Id == cohort.Id)
            .Select(c => c.EnrolledCount)
            .SingleAsync();
        finalCount.Should().Be(2);
    }

    [Fact]
    public async Task ReleaseAtZero_NeverGoesNegative()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var seatService = scope.ServiceProvider.GetRequiredService<ICohortSeatService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"seat-zero-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"SEAT-ZERO-{Guid.NewGuid():N}"[..12],
            enrolledCount: 0,
            status: CohortStatus.Open,
            capacity: 10);

        // Attempt to release seat when count is already 0
        var releaseRes = await seatService.ReleaseSeatAsync(cohort.Id);
        releaseRes.IsSuccess.Should().BeFalse();
        releaseRes.Error.Code.Should().Be("Cohort.NoSeatsToRelease");

        // Verify count remains 0 and never negative
        var count = await db.Cohorts
            .Where(c => c.Id == cohort.Id)
            .Select(c => c.EnrolledCount)
            .SingleAsync();
        count.Should().Be(0);
    }

    [Fact]
    public async Task ClosedCohort_ReservationRejected()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var seatService = scope.ServiceProvider.GetRequiredService<ICohortSeatService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"seat-closed-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"SEAT-CLS-{Guid.NewGuid():N}"[..12],
            enrolledCount: 0,
            status: CohortStatus.Draft, // Not Open
            capacity: 10);

        var res = await seatService.ReserveSeatAsync(cohort.Id);
        res.IsSuccess.Should().BeFalse();
        res.Error.Code.Should().Be("Cohort.NotOpen");

        var count = await db.Cohorts
            .Where(c => c.Id == cohort.Id)
            .Select(c => c.EnrolledCount)
            .SingleAsync();
        count.Should().Be(0);
    }

    [Fact]
    public async Task UnknownCohort_ReturnsNotFound()
    {
        using var scope = factory.Services.CreateScope();
        var seatService = scope.ServiceProvider.GetRequiredService<ICohortSeatService>();

        var nonExistentId = Guid.NewGuid();

        var resReserve = await seatService.ReserveSeatAsync(nonExistentId);
        resReserve.IsSuccess.Should().BeFalse();
        resReserve.Error.Code.Should().Be("Cohort.NotFound");

        var resRelease = await seatService.ReleaseSeatAsync(nonExistentId);
        resRelease.IsSuccess.Should().BeFalse();
        resRelease.Error.Code.Should().Be("Cohort.NotFound");
    }

    [Fact]
    public async Task Reserve_InsideOuterTransaction_RollbackLeavesEnrolledCountUnchanged()
    {
        Guid cohortId;

        // 1. Seed initial cohort with EnrolledCount = 1
        using (var setupScope = factory.Services.CreateScope())
        {
            var setupDb = setupScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var course = await CatalogTestData.SeedCourseAsync(setupDb, slug: $"seat-tx-{Guid.NewGuid():N}");
            var cohort = await CatalogTestData.SeedCohortAsync(
                setupDb,
                course.Id,
                code: $"SEAT-TX-{Guid.NewGuid():N}"[..12],
                enrolledCount: 1,
                status: CohortStatus.Open,
                capacity: 5);
            cohortId = cohort.Id;
        }

        // 2. Begin outer transaction via execution strategy, reserve seat, and then ROLLBACK
        using (var txScope = factory.Services.CreateScope())
        {
            var txDb = txScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var seatService = txScope.ServiceProvider.GetRequiredService<ICohortSeatService>();

            var strategy = txDb.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await txDb.Database.BeginTransactionAsync();

                var reserveRes = await seatService.ReserveSeatAsync(cohortId);
                reserveRes.IsSuccess.Should().BeTrue();

                // Roll back the outer transaction
                await transaction.RollbackAsync();
            });
        }

        // 3. Verify in a fresh scope that EnrolledCount is still 1 (unchanged)
        using (var verifyScope = factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var count = await verifyDb.Cohorts
                .Where(c => c.Id == cohortId)
                .Select(c => c.EnrolledCount)
                .SingleAsync();

            count.Should().Be(1, "rolled back outer transaction must leave EnrolledCount unchanged");
        }
    }
}
