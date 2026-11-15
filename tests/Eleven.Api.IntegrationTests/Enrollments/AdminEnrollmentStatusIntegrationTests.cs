using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Application.Enrollments.Status;
using Eleven.Application.Payments.Record;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Enrollments;

[Collection("IntegrationTests")]
public class AdminEnrollmentStatusIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private string GenerateAdminJwt(Guid? userId = null, params string[] permissions)
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, (userId ?? Guid.NewGuid()).ToString()),
            new(ClaimTypes.Email, "admin@eleven.academy"),
            new(ClaimTypes.Role, Roles.Admin)
        };

        if (permissions.Length == 0)
        {
            claims.Add(new("permission", Permissions.EnrollmentsRead));
            claims.Add(new("permission", Permissions.EnrollmentsWrite));
            claims.Add(new("permission", Permissions.PaymentsWrite));
        }
        else
        {
            foreach (var p in permissions)
            {
                claims.Add(new("permission", p));
            }
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<(Cohort Cohort, PricingPlan Plan, ApplicationUser Student)> SeedPrerequisitesAsync(
        decimal[] amounts,
        int capacity = 10)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"std_stat_{Guid.NewGuid():N}@eleven.academy");
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Student);
        if (role is null)
        {
            role = new ApplicationRole
            {
                Id = Guid.NewGuid(),
                Name = Roles.Student,
                NormalizedName = Roles.Student.ToUpperInvariant(),
                Description = "Student role",
                IsSystem = true
            };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }

        var hasRole = await db.UserRoles.AnyAsync(ur => ur.UserId == student.Id && ur.RoleId == role.Id);
        if (!hasRole)
        {
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = student.Id, RoleId = role.Id });
            await db.SaveChangesAsync();
        }
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_stat_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"COH_{Guid.NewGuid():N}"[..12],
            status: CohortStatus.Open,
            capacity: capacity);

        var total = amounts.Sum();
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = $"Plan_{Guid.NewGuid():N}"[..16],
            Type = amounts.Length == 1 ? PricingPlanType.Full : PricingPlanType.Monthly,
            Price = total,
            InstallmentsCount = amounts.Length,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        return (cohort, plan, student);
    }

    private async Task<EnrollmentDetailDto> CreateEnrollmentViaApiAsync(
        Guid studentId,
        Guid cohortId,
        Guid planId)
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var req = new CreateEnrollmentRequest(
            StudentId: studentId,
            CohortId: cohortId,
            PlanId: planId);

        var postRes = await _client.PostAsJsonAsync("/api/v1/admin/enrollments", req);
        postRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await postRes.Content.ReadFromJsonAsync<EnrollmentDetailDto>();
        created.Should().NotBeNull();
        return created!;
    }

    [Fact]
    public async Task ChangeStatus_Cancel_DecrementsEnrolledCount_WaivesUnpaidInstallments_AndSetsOutstandingToZero()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (cohort, plan, student) = await SeedPrerequisitesAsync([500m, 500m, 500m], capacity: 10);
        var enrollment = await CreateEnrollmentViaApiAsync(student.Id, cohort.Id, plan.Id);

        // Verify seat was reserved (EnrolledCount == 1)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var c = await db.Cohorts.FirstAsync(x => x.Id == cohort.Id);
            c.EnrolledCount.Should().Be(1);
        }

        // Pay installment 1
        var payReq = new RecordPaymentRequest(Amount: 500m, TargetInstallmentId: enrollment.Installments[0].Id);
        var payRes = await _client.PostAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/payments", payReq);
        payRes.StatusCode.Should().Be(HttpStatusCode.Created);

        // Cancel the enrollment
        var cancelReq = new ChangeEnrollmentStatusRequest(EnrollmentAction.Cancel, "Student withdrew");
        var cancelRes = await _client.PatchAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/status", cancelReq);

        cancelRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await cancelRes.Content.ReadFromJsonAsync<EnrollmentDetailDto>();
        updated.Should().NotBeNull();

        // Assert domain rules
        updated!.Status.Should().Be(EnrollmentStatus.Cancelled);
        updated.CancelledAt.Should().NotBeNull();
        updated.Notes.Should().Contain("Student withdrew");
        updated.PaidAmount.Should().Be(500m);
        updated.Outstanding.Should().Be(0m);
        updated.TotalAmount.Should().Be(500m); // Waived installments are excluded from TotalAmount

        // Installment statuses: paid one stays Paid; unpaid ones become Waived
        updated.Installments.Should().HaveCount(3);
        updated.Installments[0].Status.Should().Be(InstallmentStatus.Paid);
        updated.Installments[0].PaidAmount.Should().Be(500m);
        updated.Installments[1].Status.Should().Be(InstallmentStatus.Waived);
        updated.Installments[1].PaidAmount.Should().Be(0m);
        updated.Installments[2].Status.Should().Be(InstallmentStatus.Waived);
        updated.Installments[2].PaidAmount.Should().Be(0m);

        // Verify seat was released in DB (EnrolledCount decremented back to 0)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var c = await db.Cohorts.FirstAsync(x => x.Id == cohort.Id);
            c.EnrolledCount.Should().Be(0);
        }
    }

    [Fact]
    public async Task ChangeStatus_CancellingTwice_IsRejected()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (cohort, plan, student) = await SeedPrerequisitesAsync([1000m]);
        var enrollment = await CreateEnrollmentViaApiAsync(student.Id, cohort.Id, plan.Id);

        // 1st cancel -> OK
        var cancelReq = new ChangeEnrollmentStatusRequest(EnrollmentAction.Cancel, "Initial cancellation");
        var res1 = await _client.PatchAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/status", cancelReq);
        res1.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2nd cancel -> 409 Conflict
        var res2 = await _client.PatchAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/status", cancelReq);
        res2.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ChangeStatus_SuspendAndReactivate_Works_AndDoesNotTouchSeats()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (cohort, plan, student) = await SeedPrerequisitesAsync([1000m]);
        var enrollment = await CreateEnrollmentViaApiAsync(student.Id, cohort.Id, plan.Id);

        // Verify initial enrolled count == 1
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var c = await db.Cohorts.FirstAsync(x => x.Id == cohort.Id);
            c.EnrolledCount.Should().Be(1);
        }

        // Suspend
        var suspendReq = new ChangeEnrollmentStatusRequest(EnrollmentAction.Suspend, "Medical leave");
        var suspendRes = await _client.PatchAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/status", suspendReq);
        suspendRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var suspendedDto = await suspendRes.Content.ReadFromJsonAsync<EnrollmentDetailDto>();
        suspendedDto!.Status.Should().Be(EnrollmentStatus.Suspended);
        suspendedDto.Notes.Should().Contain("Medical leave");

        // Verify EnrolledCount is STILL 1
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var c = await db.Cohorts.FirstAsync(x => x.Id == cohort.Id);
            c.EnrolledCount.Should().Be(1);
        }

        // Reactivate
        var reactivateReq = new ChangeEnrollmentStatusRequest(EnrollmentAction.Reactivate, "Returned from leave");
        var reactivateRes = await _client.PatchAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/status", reactivateReq);
        reactivateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var reactivatedDto = await reactivateRes.Content.ReadFromJsonAsync<EnrollmentDetailDto>();
        reactivatedDto!.Status.Should().Be(EnrollmentStatus.Active);
        reactivatedDto.Notes.Should().Contain("Returned from leave");

        // Verify EnrolledCount is STILL 1
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var c = await db.Cohorts.FirstAsync(x => x.Id == cohort.Id);
            c.EnrolledCount.Should().Be(1);
        }
    }

    [Fact]
    public async Task ChangeStatus_CompletedIsTerminal()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (cohort, plan, student) = await SeedPrerequisitesAsync([1000m]);
        var enrollment = await CreateEnrollmentViaApiAsync(student.Id, cohort.Id, plan.Id);

        // Complete
        var completeReq = new ChangeEnrollmentStatusRequest(EnrollmentAction.Complete, "Course completed successfully");
        var completeRes = await _client.PatchAsJsonAsync($"/api/v1/admin/enrollments/{enrollment.Id}/status", completeReq);
        completeRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var completedDto = await completeRes.Content.ReadFromJsonAsync<EnrollmentDetailDto>();
        completedDto!.Status.Should().Be(EnrollmentStatus.Completed);

        // Any action from Completed should return 409 Conflict
        var suspendRes = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/status",
            new ChangeEnrollmentStatusRequest(EnrollmentAction.Suspend));
        suspendRes.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var cancelRes = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/status",
            new ChangeEnrollmentStatusRequest(EnrollmentAction.Cancel));
        cancelRes.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var reactivateRes = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/status",
            new ChangeEnrollmentStatusRequest(EnrollmentAction.Reactivate));
        reactivateRes.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var completeAgainRes = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/status",
            new ChangeEnrollmentStatusRequest(EnrollmentAction.Complete));
        completeAgainRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ChangeStatus_Cancel_AllowsStudentToEnrollAgainInSameCohort()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (cohort, plan, student) = await SeedPrerequisitesAsync([1000m]);
        var firstEnrollment = await CreateEnrollmentViaApiAsync(student.Id, cohort.Id, plan.Id);

        // Cancel first enrollment
        var cancelReq = new ChangeEnrollmentStatusRequest(EnrollmentAction.Cancel, "Cancelled first");
        var cancelRes = await _client.PatchAsJsonAsync($"/api/v1/admin/enrollments/{firstEnrollment.Id}/status", cancelReq);
        cancelRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Re-enroll same student in same cohort -> 201 Created
        var secondEnrollment = await CreateEnrollmentViaApiAsync(student.Id, cohort.Id, plan.Id);
        secondEnrollment.Id.Should().NotBe(firstEnrollment.Id);
        secondEnrollment.Status.Should().Be(EnrollmentStatus.Active);

        // Verify both enrollments exist in DB
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var count = await db.Enrollments.CountAsync(e => e.StudentId == student.Id && e.CohortId == cohort.Id);
        count.Should().Be(2);
    }

    [Fact]
    public async Task ChangeStatus_WithoutPermission_Returns403Forbidden()
    {
        // Token has only enrollments.read, missing enrollments.write
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            GenerateAdminJwt(permissions: [Permissions.EnrollmentsRead]));

        var res = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/enrollments/{Guid.NewGuid()}/status",
            new ChangeEnrollmentStatusRequest(EnrollmentAction.Suspend));

        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChangeStatus_Anonymous_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var res = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/enrollments/{Guid.NewGuid()}/status",
            new ChangeEnrollmentStatusRequest(EnrollmentAction.Suspend));

        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChangeStatus_NonExistentEnrollment_Returns404NotFound()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var res = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/enrollments/{Guid.NewGuid()}/status",
            new ChangeEnrollmentStatusRequest(EnrollmentAction.Suspend));

        res.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ChangeStatus_ValidationFailure_ReasonTooLong_Returns400BadRequest()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt());

        var (cohort, plan, student) = await SeedPrerequisitesAsync([1000m]);
        var enrollment = await CreateEnrollmentViaApiAsync(student.Id, cohort.Id, plan.Id);

        var longReason = new string('A', 501);
        var res = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/enrollments/{enrollment.Id}/status",
            new ChangeEnrollmentStatusRequest(EnrollmentAction.Suspend, longReason));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
