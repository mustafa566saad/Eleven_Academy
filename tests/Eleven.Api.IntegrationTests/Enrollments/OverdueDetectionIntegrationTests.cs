using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Catalog.Enrollments;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Eleven.Api.IntegrationTests.Enrollments;

[Collection("IntegrationTests")]
public class OverdueDetectionIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly DateOnly _today = new(2026, 11, 15);

    private async Task<(Enrollment Enrollment, List<Installment> Installments)> SeedEnrollmentWithCustomInstallmentsAsync(
        EnrollmentStatus enrollmentStatus,
        params (DateOnly DueDate, decimal Amount, decimal PaidAmount, InstallmentStatus Status)[] installmentsData)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"std_ovd_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_ovd_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"COH_{Guid.NewGuid():N}"[..12],
            status: CohortStatus.Open,
            capacity: 20);

        var total = installmentsData.Sum(x => x.Amount);
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = $"Plan_{Guid.NewGuid():N}"[..16],
            Type = installmentsData.Length == 1 ? PricingPlanType.Full : PricingPlanType.Monthly,
            Price = total,
            InstallmentsCount = installmentsData.Length,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        var priceData = new SnapshotPriceData(
            planType: plan.Type,
            subtotal: total,
            appliedDiscounts: Array.Empty<AppliedDiscount>(),
            total: total,
            installments: installmentsData.Select(x => x.Amount).ToArray(),
            currency: "EGP",
            calculatedAt: DateTimeOffset.UtcNow);

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(
            db,
            student.Id,
            cohort.Id,
            plan.Id,
            status: enrollmentStatus,
            priceData: priceData);

        var installments = new List<Installment>();
        for (int i = 0; i < installmentsData.Length; i++)
        {
            var data = installmentsData[i];
            var inst = await EnrollmentTestData.SeedInstallmentAsync(
                db,
                enrollment.Id,
                sequence: i + 1,
                dueDate: data.DueDate,
                amount: data.Amount,
                paidAmount: data.PaidAmount,
                status: data.Status);
            installments.Add(inst);
        }

        return (enrollment, installments);
    }

    [Fact]
    public async Task MarkOverdueAsync_DueYesterdayPending_BecomesOverdue_AndDueTodayStaysPending()
    {
        using var scope = factory.Services.CreateScope();
        var overdueService = scope.ServiceProvider.GetRequiredService<IOverdueDetectionService>();

        // Clear any pre-existing pending past-due installments from previous tests in the shared database
        await overdueService.MarkOverdueAsync(_today);

        var (_, installments) = await SeedEnrollmentWithCustomInstallmentsAsync(
            EnrollmentStatus.Active,
            (_today.AddDays(-1), 500m, 0m, InstallmentStatus.Pending), // due yesterday -> should become Overdue
            (_today, 500m, 0m, InstallmentStatus.Pending)              // due today -> must stay Pending
        );

        var updatedCount = await overdueService.MarkOverdueAsync(_today);
        updatedCount.Should().Be(1);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var instYesterday = await verifyDb.Installments.FirstAsync(i => i.Id == installments[0].Id);
        var instToday = await verifyDb.Installments.FirstAsync(i => i.Id == installments[1].Id);

        instYesterday.Status.Should().Be(InstallmentStatus.Overdue);
        instToday.Status.Should().Be(InstallmentStatus.Pending);
    }

    [Fact]
    public async Task MarkOverdueAsync_PaidWaivedAndCancelledEnrollments_AreUntouched()
    {
        using var scope = factory.Services.CreateScope();
        var overdueService = scope.ServiceProvider.GetRequiredService<IOverdueDetectionService>();

        // Active enrollment with Paid and Waived installments
        var (_, activeInstallments) = await SeedEnrollmentWithCustomInstallmentsAsync(
            EnrollmentStatus.Active,
            (_today.AddDays(-5), 500m, 500m, InstallmentStatus.Paid),   // Paid
            (_today.AddDays(-5), 500m, 0m, InstallmentStatus.Waived)    // Waived
        );

        // Cancelled enrollment with a Pending past-due installment
        var (_, cancelledInstallments) = await SeedEnrollmentWithCustomInstallmentsAsync(
            EnrollmentStatus.Cancelled,
            (_today.AddDays(-5), 500m, 0m, InstallmentStatus.Pending)
        );

        // Completed enrollment with a Pending past-due installment
        var (_, completedInstallments) = await SeedEnrollmentWithCustomInstallmentsAsync(
            EnrollmentStatus.Completed,
            (_today.AddDays(-5), 500m, 0m, InstallmentStatus.Pending)
        );

        var updatedCount = await overdueService.MarkOverdueAsync(_today);
        updatedCount.Should().Be(0);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var instPaid = await verifyDb.Installments.FirstAsync(i => i.Id == activeInstallments[0].Id);
        var instWaived = await verifyDb.Installments.FirstAsync(i => i.Id == activeInstallments[1].Id);
        var instCancelled = await verifyDb.Installments.FirstAsync(i => i.Id == cancelledInstallments[0].Id);
        var instCompleted = await verifyDb.Installments.FirstAsync(i => i.Id == completedInstallments[0].Id);

        instPaid.Status.Should().Be(InstallmentStatus.Paid);
        instWaived.Status.Should().Be(InstallmentStatus.Waived);
        instCancelled.Status.Should().Be(InstallmentStatus.Pending);
        instCompleted.Status.Should().Be(InstallmentStatus.Pending);
    }

    [Fact]
    public async Task MarkOverdueAsync_SecondRun_ReturnsZero()
    {
        using var scope = factory.Services.CreateScope();
        var overdueService = scope.ServiceProvider.GetRequiredService<IOverdueDetectionService>();

        await SeedEnrollmentWithCustomInstallmentsAsync(
            EnrollmentStatus.Active,
            (_today.AddDays(-3), 500m, 0m, InstallmentStatus.Pending)
        );

        var firstRun = await overdueService.MarkOverdueAsync(_today);
        firstRun.Should().Be(1);

        var secondRun = await overdueService.MarkOverdueAsync(_today);
        secondRun.Should().Be(0);
    }

    [Fact]
    public async Task OverdueDetectionHostedService_WhenDisabled_DoesNotRun()
    {
        var spyService = new SpyOverdueDetectionService();
        var services = new ServiceCollection();
        services.AddScoped<IOverdueDetectionService>(_ => spyService);
        services.AddSingleton<IDateTimeProvider>(new FakeDateTimeProvider());
        services.AddSingleton(Options.Create(new AcademyOptions { TimeZone = "Africa/Cairo" }));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Overdue:Enabled"] = "false"
            })
            .Build();

        var serviceProvider = services.BuildServiceProvider();
        var hostedService = new OverdueDetectionHostedService(
            serviceProvider,
            config,
            NullLogger<OverdueDetectionHostedService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await hostedService.StartAsync(cts.Token);
        await hostedService.StopAsync(CancellationToken.None);

        spyService.InvocationCount.Should().Be(0);
    }

    [Fact]
    public async Task OverdueDetectionHostedService_WhenEnabled_RunsDetectionAtStartup()
    {
        var spyService = new SpyOverdueDetectionService();
        var services = new ServiceCollection();
        services.AddScoped<IOverdueDetectionService>(_ => spyService);
        services.AddSingleton<IDateTimeProvider>(new FakeDateTimeProvider());
        services.AddSingleton(Options.Create(new AcademyOptions { TimeZone = "Africa/Cairo" }));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Overdue:Enabled"] = "true",
                ["Overdue:IntervalHours"] = "24"
            })
            .Build();

        var serviceProvider = services.BuildServiceProvider();
        var hostedService = new OverdueDetectionHostedService(
            serviceProvider,
            config,
            NullLogger<OverdueDetectionHostedService>.Instance);

        // StartAsync launches ExecuteAsync in background. Give it a moment to run the startup detection.
        await hostedService.StartAsync(CancellationToken.None);
        await Task.Delay(100);
        await hostedService.StopAsync(CancellationToken.None);

        spyService.InvocationCount.Should().Be(1);
    }

    [Fact]
    public async Task OverdueDetectionHostedService_WhenExceptionOccurs_DoesNotStopHost()
    {
        var faultingService = new FaultingOverdueDetectionService();
        var services = new ServiceCollection();
        services.AddScoped<IOverdueDetectionService>(_ => faultingService);
        services.AddSingleton<IDateTimeProvider>(new FakeDateTimeProvider());
        services.AddSingleton(Options.Create(new AcademyOptions { TimeZone = "Africa/Cairo" }));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Overdue:Enabled"] = "true",
                ["Overdue:IntervalHours"] = "24"
            })
            .Build();

        var serviceProvider = services.BuildServiceProvider();
        var hostedService = new OverdueDetectionHostedService(
            serviceProvider,
            config,
            NullLogger<OverdueDetectionHostedService>.Instance);

        // Run detection - should catch exception and not rethrow
        var act = async () => await hostedService.RunDetectionAsync(CancellationToken.None);
        await act.Should().NotThrowAsync();
        faultingService.AttemptCount.Should().Be(1);
    }

    private class SpyOverdueDetectionService : IOverdueDetectionService
    {
        public int InvocationCount { get; private set; }
        public DateOnly? LastRecordedDate { get; private set; }

        public Task<int> MarkOverdueAsync(DateOnly today, CancellationToken cancellationToken = default)
        {
            InvocationCount++;
            LastRecordedDate = today;
            return Task.FromResult(0);
        }
    }

    private class FaultingOverdueDetectionService : IOverdueDetectionService
    {
        public int AttemptCount { get; private set; }

        public Task<int> MarkOverdueAsync(DateOnly today, CancellationToken cancellationToken = default)
        {
            AttemptCount++;
            throw new InvalidOperationException("Simulated database failure during overdue detection.");
        }
    }
}
