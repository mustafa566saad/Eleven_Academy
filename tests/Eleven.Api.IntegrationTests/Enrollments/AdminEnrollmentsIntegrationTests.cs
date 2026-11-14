using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Enrollments.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Domain.Enums;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Enrollments;

public class AdminEnrollmentsIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private string GenerateAdminJwt()
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Email, "admin@eleven.academy"),
            new(ClaimTypes.Role, Roles.Admin),
            new("permission", Permissions.EnrollmentsRead),
            new("permission", Permissions.EnrollmentsWrite),
            new("permission", Permissions.EnrollmentsDelete)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string GenerateStudentJwt()
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Email, "student@eleven.academy"),
            new(ClaimTypes.Role, Roles.Student)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task<ApplicationUser> CreateStudentUserAsync(ElevenDbContext db, string email)
    {
        var user = await EnrollmentTestData.SeedStudentUserAsync(db, email);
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

        var hasRole = await db.UserRoles.AnyAsync(ur => ur.UserId == user.Id && ur.RoleId == role.Id);
        if (!hasRole)
        {
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
            await db.SaveChangesAsync();
        }

        return user;
    }

    private static async Task<PricingPlan> CreatePlanAsync(
        ElevenDbContext db,
        Guid courseId,
        PricingPlanType type,
        decimal price,
        int installmentsCount = 1)
    {
        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = courseId,
            Name = $"{type} Plan",
            Type = type,
            Price = price,
            InstallmentsCount = installmentsCount,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();
        return plan;
    }

    [Fact]
    public async Task Create_Returns201Created_AndLocationHeader()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await CreateStudentUserAsync(db, $"std_api_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_api_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 10);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1200m);

        var request = new CreateEnrollmentRequest(
            StudentId: student.Id,
            CohortId: cohort.Id,
            PlanId: plan.Id,
            Notes: "Created via admin API endpoint");

        var response = await _client.PostAsJsonAsync("/api/v1/admin/enrollments", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();

        var detail = await response.Content.ReadFromJsonAsync<EnrollmentDetailDto>();
        detail.Should().NotBeNull();
        detail!.StudentId.Should().Be(student.Id);
        detail.CohortId.Should().Be(cohort.Id);
        detail.PlanId.Should().Be(plan.Id);
        detail.Status.Should().Be(EnrollmentStatus.Active);
        detail.TotalAmount.Should().Be(1200m);
        detail.Installments.Should().HaveCount(1);
    }

    [Fact]
    public async Task Create_InvalidRequest_Returns400_ValidationErrorsAsDictionary()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var invalidRequest = new CreateEnrollmentRequest(
            StudentId: Guid.Empty,
            CohortId: Guid.Empty,
            PlanId: Guid.Empty);

        var response = await _client.PostAsJsonAsync("/api/v1/admin/enrollments", invalidRequest);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Errors.Should().NotBeNull();
        problem.Errors.Keys.Should().Contain(k => k.Equals("StudentId", StringComparison.OrdinalIgnoreCase));
        problem.Errors.Keys.Should().Contain(k => k.Equals("CohortId", StringComparison.OrdinalIgnoreCase));
        problem.Errors.Keys.Should().Contain(k => k.Equals("PlanId", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetAll_FiltersAndPagination_ReturnsExpectedPages()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var studentA = await CreateStudentUserAsync(db, $"std_a_{Guid.NewGuid():N}@eleven.academy");
        var studentB = await CreateStudentUserAsync(db, $"std_b_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_flt_{Guid.NewGuid():N}");
        var cohort1 = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH1_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 10);
        var cohort2 = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH2_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 10);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);

        // Seed 2 enrollments
        await EnrollmentTestData.SeedEnrollmentAsync(db, studentA.Id, cohort1.Id, plan.Id, EnrollmentStatus.Active);
        await EnrollmentTestData.SeedEnrollmentAsync(db, studentB.Id, cohort2.Id, plan.Id, EnrollmentStatus.Active);

        // 1. Filter by studentId
        var resStudent = await _client.GetFromJsonAsync<PagedResult<AdminEnrollmentSummaryDto>>(
            $"/api/v1/admin/enrollments?studentId={studentA.Id}");
        resStudent.Should().NotBeNull();
        resStudent!.Items.Should().ContainSingle();
        resStudent.Items[0].StudentId.Should().Be(studentA.Id);

        // 2. Filter by cohortId
        var resCohort = await _client.GetFromJsonAsync<PagedResult<AdminEnrollmentSummaryDto>>(
            $"/api/v1/admin/enrollments?cohortId={cohort2.Id}");
        resCohort.Should().NotBeNull();
        resCohort!.Items.Should().ContainSingle();
        resCohort.Items[0].CohortId.Should().Be(cohort2.Id);

        // 3. Filter by status
        var resStatus = await _client.GetFromJsonAsync<PagedResult<AdminEnrollmentSummaryDto>>(
            $"/api/v1/admin/enrollments?status={EnrollmentStatus.Suspended}&studentId={studentA.Id}");
        resStatus.Should().NotBeNull();
        resStatus!.Items.Should().BeEmpty();

        // 4. Pagination
        var resPaged = await _client.GetFromJsonAsync<PagedResult<AdminEnrollmentSummaryDto>>(
            "/api/v1/admin/enrollments?page=1&pageSize=1");
        resPaged.Should().NotBeNull();
        resPaged!.Items.Should().HaveCount(1);
        resPaged.Page.Should().Be(1);
        resPaged.PageSize.Should().Be(1);
        resPaged.TotalCount.Should().BeGreaterThanOrEqualTo(2);
        resPaged.HasNextPage.Should().BeTrue();
    }

    [Fact]
    public async Task GetById_ExistingId_Returns200WithDetail_AndUnknownId_Returns404()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await CreateStudentUserAsync(db, $"std_get_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_get_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 10);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Full, 1000m);

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(db, student.Id, cohort.Id, plan.Id);

        // Existing enrollment
        var response = await _client.GetAsync($"/api/v1/admin/enrollments/{enrollment.Id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await response.Content.ReadFromJsonAsync<EnrollmentDetailDto>();
        detail.Should().NotBeNull();
        detail!.Id.Should().Be(enrollment.Id);

        // Unknown enrollment
        var notFoundResponse = await _client.GetAsync($"/api/v1/admin/enrollments/{Guid.NewGuid()}");
        notFoundResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetInstallments_EffectiveOverdue_WithFakeClockMovedPastDueDate_AndBalanceNumbers()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var fakeClock = (FakeDateTimeProvider)factory.Services.GetRequiredService<IDateTimeProvider>();

        // Pin the clock to 2026-06-01
        fakeClock.SetUtcNow(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));

        var student = await CreateStudentUserAsync(db, $"std_inst_{Guid.NewGuid():N}@eleven.academy");
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs_inst_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}"[..12], status: CohortStatus.Open, capacity: 10);
        var plan = await CreatePlanAsync(db, course.Id, PricingPlanType.Monthly, 2000m, installmentsCount: 2);

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(db, student.Id, cohort.Id, plan.Id);
        await EnrollmentTestData.SeedInstallmentAsync(
            db, enrollment.Id, sequence: 1, dueDate: new DateOnly(2026, 6, 1), amount: 1000m, paidAmount: 0m, status: InstallmentStatus.Pending);
        await EnrollmentTestData.SeedInstallmentAsync(
            db, enrollment.Id, sequence: 2, dueDate: new DateOnly(2026, 7, 1), amount: 1000m, paidAmount: 0m, status: InstallmentStatus.Pending);

        try
        {
            // Move clock 14 days ahead (to 2026-06-15) -> installment 1 due date 2026-06-01 is now in the past!
            fakeClock.SetUtcNow(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));

            var response = await _client.GetAsync($"/api/v1/admin/enrollments/{enrollment.Id}/installments");
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var dto = await response.Content.ReadFromJsonAsync<EnrollmentInstallmentsDto>();
            dto.Should().NotBeNull();
            dto!.EnrollmentId.Should().Be(enrollment.Id);

            // Installments check
            dto.Items.Should().HaveCount(2);

            var item1 = dto.Items.First(i => i.Sequence == 1);
            item1.DueDate.Should().Be(new DateOnly(2026, 6, 1));
            item1.Amount.Should().Be(1000m);
            item1.PaidAmount.Should().Be(0m);
            item1.Remaining.Should().Be(1000m);
            item1.Status.Should().Be(InstallmentStatus.Pending); // DB status unchanged
            item1.EffectiveStatus.Should().Be(InstallmentStatus.Overdue); // Effective status derived at read time

            var item2 = dto.Items.First(i => i.Sequence == 2);
            item2.DueDate.Should().Be(new DateOnly(2026, 7, 1));
            item2.Amount.Should().Be(1000m);
            item2.PaidAmount.Should().Be(0m);
            item2.Remaining.Should().Be(1000m);
            item2.EffectiveStatus.Should().Be(InstallmentStatus.Pending);

            // Balance check
            dto.Balance.TotalAmount.Should().Be(2000m);
            dto.Balance.PaidAmount.Should().Be(0m);
            dto.Balance.Outstanding.Should().Be(2000m);
            dto.Balance.OverdueAmount.Should().Be(1000m);
            dto.Balance.OverdueCount.Should().Be(1);
        }
        finally
        {
            // Reset clock
            fakeClock.SetUtcNow(DateTimeOffset.UtcNow);
        }
    }

    [Fact]
    public async Task GetInstallments_UnknownEnrollmentId_Returns404()
    {
        var adminToken = GenerateAdminJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.GetAsync($"/api/v1/admin/enrollments/{Guid.NewGuid()}/installments");
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Endpoints_NonAdminUser_Returns403Forbidden()
    {
        var studentToken = GenerateStudentJwt();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var dummyId = Guid.NewGuid();

        var resPost = await _client.PostAsJsonAsync("/api/v1/admin/enrollments", new CreateEnrollmentRequest(dummyId, dummyId, dummyId));
        resPost.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var resGetAll = await _client.GetAsync("/api/v1/admin/enrollments");
        resGetAll.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var resGetById = await _client.GetAsync($"/api/v1/admin/enrollments/{dummyId}");
        resGetById.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var resGetInst = await _client.GetAsync($"/api/v1/admin/enrollments/{dummyId}/installments");
        resGetInst.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Endpoints_AnonymousUser_Returns401Unauthorized()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var dummyId = Guid.NewGuid();

        var resPost = await _client.PostAsJsonAsync("/api/v1/admin/enrollments", new CreateEnrollmentRequest(dummyId, dummyId, dummyId));
        resPost.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var resGetAll = await _client.GetAsync("/api/v1/admin/enrollments");
        resGetAll.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var resGetById = await _client.GetAsync($"/api/v1/admin/enrollments/{dummyId}");
        resGetById.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var resGetInst = await _client.GetAsync($"/api/v1/admin/enrollments/{dummyId}/installments");
        resGetInst.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
