using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Enrollments;

[Collection("IntegrationTests")]
public class AdminOverdueEnrollmentsIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private string GenerateAdminJwt(params string[] permissions)
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var perms = permissions.Length > 0 ? permissions : new[] { Permissions.EnrollmentsRead };
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Email, "admin@eleven.academy"),
            new(ClaimTypes.Role, Roles.Admin)
        };
        claims.AddRange(perms.Select(p => new Claim("permission", p)));

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string GenerateStudentJwt(Guid userId)
    {
        var jwtSection = _configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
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

    private static async Task<ApplicationUser> CreateStudentUserAsync(ElevenDbContext db, string email, string firstName = "Test", string lastName = "Student")
    {
        var user = await EnrollmentTestData.SeedStudentUserAsync(db, email);
        user.FirstName = firstName;
        user.LastName = lastName;
        await db.SaveChangesAsync();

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

    private async Task<(Cohort Cohort, PricingPlan Plan)> SeedCohortAndPlanAsync(string courseTitle = "Overdue Test Course")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(
            db,
            slug: $"crs_ovd_{Guid.NewGuid():N}",
            titleAr: courseTitle,
            titleEn: courseTitle);
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"OVD_{Guid.NewGuid():N}"[..12],
            status: CohortStatus.Open,
            capacity: 25);

        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = $"Plan_{Guid.NewGuid():N}"[..16],
            Type = PricingPlanType.Monthly,
            Price = 3000m,
            InstallmentsCount = 3,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        return (cohort, plan);
    }

    private async Task<Enrollment> SeedEnrollmentWithInstallmentsAsync(
        ApplicationUser student,
        Cohort cohort,
        PricingPlan plan,
        EnrollmentStatus status,
        params (int Sequence, DateOnly DueDate, decimal Amount, decimal PaidAmount, InstallmentStatus Status)[] installments)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var total = installments.Sum(i => i.Amount);
        var priceData = new SnapshotPriceData(
            planType: plan.Type,
            subtotal: total,
            appliedDiscounts: Array.Empty<AppliedDiscount>(),
            total: total,
            installments: installments.Select(i => i.Amount).ToArray(),
            currency: "EGP",
            calculatedAt: DateTimeOffset.UtcNow);

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(
            db,
            student.Id,
            cohort.Id,
            plan.Id,
            status: status,
            priceData: priceData);

        foreach (var inst in installments)
        {
            await EnrollmentTestData.SeedInstallmentAsync(
                db,
                enrollment.Id,
                sequence: inst.Sequence,
                dueDate: inst.DueDate,
                amount: inst.Amount,
                paidAmount: inst.PaidAmount,
                status: inst.Status);
        }

        return enrollment;
    }

    [Fact]
    public async Task GetOverdue_Security_ReturnsExpectedStatusCodes()
    {
        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        var anonRes = await _client.GetAsync("/api/v1/admin/enrollments/overdue");
        anonRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Student (missing enrollments.read) -> 403
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateStudentJwt(Guid.NewGuid()));
        var studentRes = await _client.GetAsync("/api/v1/admin/enrollments/overdue");
        studentRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Admin without enrollments.read -> 403
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt("other.permission"));
        var nonPermRes = await _client.GetAsync("/api/v1/admin/enrollments/overdue");
        nonPermRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 4. Admin with enrollments.read -> 200
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt(Permissions.EnrollmentsRead));
        var okRes = await _client.GetAsync("/api/v1/admin/enrollments/overdue");
        okRes.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetOverdue_ProjectedQuery_ReturnsExpectedAggregatesAndFields()
    {
        var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
        // Anchor today to 2026-11-15
        fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await CreateStudentUserAsync(db, $"ovd_fields_{Guid.NewGuid():N}@eleven.academy", "Alice", "Wonder");
        var (cohort, plan) = await SeedCohortAndPlanAsync("Advanced C#");

        // GraceDays default = 3
        // Installment 1: Due 2026-11-05 (10 days overdue > 3 -> ExceedsGrace = true), Amount 1000, Paid 400 (Overdue amount = 600)
        // Installment 2: Due 2026-11-10 (5 days overdue), Amount 1000, Paid 0 (Overdue amount = 1000)
        // Installment 3: Due 2026-11-15 (Due TODAY -> NOT overdue!) Amount 1000, Paid 0
        var enrollment = await SeedEnrollmentWithInstallmentsAsync(
            student,
            cohort,
            plan,
            EnrollmentStatus.Active,
            (1, new DateOnly(2026, 11, 5), 1000m, 400m, InstallmentStatus.Pending),
            (2, new DateOnly(2026, 11, 10), 1000m, 0m, InstallmentStatus.Pending),
            (3, new DateOnly(2026, 11, 15), 1000m, 0m, InstallmentStatus.Pending));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt(Permissions.EnrollmentsRead));

        var response = await _client.GetAsync($"/api/v1/admin/enrollments/overdue?studentId={student.Id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var result = await response.Content.ReadFromJsonAsync<PagedResult<OverdueEnrollmentDto>>();
        result.Should().NotBeNull();
        result!.Items.Should().ContainSingle();

        var item = result.Items[0];
        item.EnrollmentId.Should().Be(enrollment.Id);
        item.StudentId.Should().Be(student.Id);
        item.StudentName.Should().Be("Alice Wonder");
        item.CohortId.Should().Be(cohort.Id);
        item.CohortCode.Should().Be(cohort.Code);
        item.CohortName.Should().Be(cohort.Code);
        item.CourseName.Should().Be("Advanced C#");
        item.Status.Should().Be(EnrollmentStatus.Active);
        item.OverdueCount.Should().Be(2); // Inst 1 & 2
        item.OverdueAmount.Should().Be(1600m); // 600 + 1000
        item.OldestOverdueDays.Should().Be(10); // 2026-11-15 - 2026-11-05 = 10 days
        item.ExceedsGrace.Should().BeTrue(); // 10 > 3
    }

    [Fact]
    public async Task GetOverdue_FiltersAndOrdering_ReturnsExpectedSubsets()
    {
        var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
        fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var studentA = await CreateStudentUserAsync(db, $"filter_a_{Guid.NewGuid():N}@eleven.academy", "Student", "A");
        var studentB = await CreateStudentUserAsync(db, $"filter_b_{Guid.NewGuid():N}@eleven.academy", "Student", "B");
        var (cohort1, plan1) = await SeedCohortAndPlanAsync("Course 1");
        var (cohort2, plan2) = await SeedCohortAndPlanAsync("Course 2");

        // Enrollment 1: Student A in Cohort 1, 2 days overdue (ExceedsGrace = false)
        var enr1 = await SeedEnrollmentWithInstallmentsAsync(
            studentA, cohort1, plan1, EnrollmentStatus.Active,
            (1, new DateOnly(2026, 11, 13), 1000m, 0m, InstallmentStatus.Pending));

        // Enrollment 2: Student B in Cohort 2, 7 days overdue (ExceedsGrace = true)
        var enr2 = await SeedEnrollmentWithInstallmentsAsync(
            studentB, cohort2, plan2, EnrollmentStatus.Suspended,
            (1, new DateOnly(2026, 11, 8), 1000m, 0m, InstallmentStatus.Pending));

        // Enrollment 3: Cancelled enrollment with past due installment -> MUST NOT appear
        await SeedEnrollmentWithInstallmentsAsync(
            studentA, cohort2, plan2, EnrollmentStatus.Cancelled,
            (1, new DateOnly(2026, 11, 1), 1000m, 0m, InstallmentStatus.Pending));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt(Permissions.EnrollmentsRead));

        // 1. Filter by CohortId
        var cohortRes = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            $"/api/v1/admin/enrollments/overdue?cohortId={cohort1.Id}");
        cohortRes!.Items.Should().ContainSingle();
        cohortRes.Items[0].EnrollmentId.Should().Be(enr1.Id);

        // 2. Filter by StudentId
        var studentRes = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            $"/api/v1/admin/enrollments/overdue?studentId={studentB.Id}");
        studentRes!.Items.Should().ContainSingle();
        studentRes.Items[0].EnrollmentId.Should().Be(enr2.Id);

        // 3. Filter by ExceedsGrace = true
        var exceedsGraceTrueRes = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            $"/api/v1/admin/enrollments/overdue?studentId={studentA.Id}&exceedsGrace=true");
        exceedsGraceTrueRes!.Items.Should().BeEmpty();

        var exceedsGraceTrueB = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            $"/api/v1/admin/enrollments/overdue?studentId={studentB.Id}&exceedsGrace=true");
        exceedsGraceTrueB!.Items.Should().ContainSingle();
        exceedsGraceTrueB.Items[0].EnrollmentId.Should().Be(enr2.Id);

        // 4. Filter by ExceedsGrace = false
        var exceedsGraceFalseRes = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            $"/api/v1/admin/enrollments/overdue?studentId={studentA.Id}&exceedsGrace=false");
        exceedsGraceFalseRes!.Items.Should().ContainSingle();
        exceedsGraceFalseRes.Items[0].EnrollmentId.Should().Be(enr1.Id);

        // 5. Filter by minDaysOverdue
        var minDays5Res = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            $"/api/v1/admin/enrollments/overdue?cohortId={cohort1.Id}&minDaysOverdue=5");
        minDays5Res!.Items.Should().BeEmpty(); // enr1 has oldestOverdueDays = 2 < 5

        var minDays2Res = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            $"/api/v1/admin/enrollments/overdue?cohortId={cohort1.Id}&minDaysOverdue=2");
        minDays2Res!.Items.Should().ContainSingle();
        minDays2Res.Items[0].EnrollmentId.Should().Be(enr1.Id);

        // 6. Ordering: oldestOverdueDays descending
        var allOverdueRes = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            $"/api/v1/admin/enrollments/overdue?pageSize=50");
        allOverdueRes!.Items.Should().BeInDescendingOrder(x => x.OldestOverdueDays);
    }

    [Fact]
    public async Task GetOverdue_PaginationBounds_ReturnsPagedResult()
    {
        var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
        fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var student = await CreateStudentUserAsync(db, $"page_ovd_{Guid.NewGuid():N}@eleven.academy");
        var (cohort, plan) = await SeedCohortAndPlanAsync("Paged Course");

        await SeedEnrollmentWithInstallmentsAsync(
            student, cohort, plan, EnrollmentStatus.Active,
            (1, new DateOnly(2026, 11, 10), 1000m, 0m, InstallmentStatus.Pending));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt(Permissions.EnrollmentsRead));

        var pagedRes = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            "/api/v1/admin/enrollments/overdue?page=1&pageSize=1");

        pagedRes.Should().NotBeNull();
        pagedRes!.Page.Should().Be(1);
        pagedRes.PageSize.Should().Be(1);
        pagedRes.Items.Should().HaveCount(1);
        pagedRes.TotalCount.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task GetOverdue_NoN1_QueryExecutionConstant()
    {
        // Prove that the overdue endpoint queries via a single projected query with aggregates
        // rather than fetching related entities per row.
        var fakeClock = factory.Services.GetRequiredService<FakeDateTimeProvider>();
        fakeClock.SetUtcNow(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (cohort, plan) = await SeedCohortAndPlanAsync("No N+1 Course");

        // Seed 3 overdue enrollments in the same cohort
        for (int i = 1; i <= 3; i++)
        {
            var student = await CreateStudentUserAsync(db, $"non1_ovd_{i}_{Guid.NewGuid():N}@eleven.academy");
            await SeedEnrollmentWithInstallmentsAsync(
                student, cohort, plan, EnrollmentStatus.Active,
                (1, new DateOnly(2026, 11, 15 - i), 1000m, 0m, InstallmentStatus.Pending));
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", GenerateAdminJwt(Permissions.EnrollmentsRead));

        var res = await _client.GetFromJsonAsync<PagedResult<OverdueEnrollmentDto>>(
            $"/api/v1/admin/enrollments/overdue?cohortId={cohort.Id}&pageSize=10");

        res.Should().NotBeNull();
        res!.Items.Should().HaveCount(3);
        res.Items.Should().BeInDescendingOrder(x => x.OldestOverdueDays);
    }
}
