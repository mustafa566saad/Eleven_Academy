using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Cohorts.DTOs;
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

namespace Eleven.Api.IntegrationTests.Materials;

[Collection("IntegrationTests")]
public class MeCohortMaterialsIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();

    private string BuildJwt(Guid userId, string email, string role, params string[] permissions)
    {
        var jwt = _config.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, role)
        };
        claims.AddRange(permissions.Select(p => new Claim("permission", p)));

        var token = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task SetEnforcePaymentBlockAsync(bool enabled)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var setting = await db.SiteSettings.FirstOrDefaultAsync(s => s.Key == "EnforcePaymentBlock");
        if (setting is null)
        {
            db.SiteSettings.Add(new SiteSetting
            {
                Id = Guid.NewGuid(),
                Key = "EnforcePaymentBlock",
                Value = enabled ? "true" : "false",
                ValueType = "Boolean",
                IsPublic = false,
                Description = "Enforce overdue payment block"
            });
        }
        else
        {
            setting.Value = enabled ? "true" : "false";
        }

        await db.SaveChangesAsync();
    }

    private async Task<(Cohort Cohort, PricingPlan Plan)> SeedCohortAndPlanAsync(ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"me_mat_{Guid.NewGuid():N}", isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(
            db, course.Id, code: $"MMAT_{Guid.NewGuid():N}"[..14], status: CohortStatus.Open, capacity: 25);

        var plan = new PricingPlan
        {
            Id = Guid.NewGuid(),
            CourseId = course.Id,
            Name = $"Plan_{Guid.NewGuid():N}"[..16],
            Type = PricingPlanType.Full,
            Price = 1000m,
            InstallmentsCount = 1,
            IsActive = true
        };
        db.PricingPlans.Add(plan);
        await db.SaveChangesAsync();

        return (cohort, plan);
    }

    private static async Task<(Material Material, byte[] Bytes)> SeedStoredMaterialAsync(
        ElevenDbContext db,
        IFileStorage fileStorage,
        Guid cohortId,
        string title = "Week 1 Guide",
        string originalFileName = "guide.pdf",
        int displayOrder = 1)
    {
        var pdfBytes = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF"u8.ToArray();
        using var stream = new MemoryStream(pdfBytes);
        var key = await fileStorage.SaveAsync(stream, originalFileName, "application/pdf", $"private/materials/{cohortId}");

        var material = await PortalTestData.SeedMaterialAsync(
            db,
            cohortId,
            title: title,
            description: "Course handout PDF",
            type: MaterialType.Document,
            fileKey: key,
            originalFileName: originalFileName,
            sizeBytes: pdfBytes.Length,
            displayOrder: displayOrder);

        return (material, pdfBytes);
    }

    private static async Task<ApplicationUser> SeedStudentWithOverdueOrSuspendedEnrollmentAsync(
        ElevenDbContext db,
        Cohort cohort,
        PricingPlan plan,
        EnrollmentStatus status,
        DateOnly installmentDueDate)
    {
        var email = $"stu_{Guid.NewGuid():N}@eleven.academy";
        var student = await EnrollmentTestData.SeedStudentUserAsync(db, email);

        var role = await db.Roles.FirstAsync(r => r.Name == Roles.Student);
        if (!await db.UserRoles.AnyAsync(ur => ur.UserId == student.Id && ur.RoleId == role.Id))
        {
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = student.Id, RoleId = role.Id });
            await db.SaveChangesAsync();
        }

        var enrollment = await EnrollmentTestData.SeedEnrollmentAsync(db, student.Id, cohort.Id, plan.Id, status);
        await EnrollmentTestData.SeedInstallmentAsync(
            db,
            enrollment.Id,
            sequence: 1,
            dueDate: installmentDueDate,
            amount: 1000m,
            paidAmount: 0m,
            status: InstallmentStatus.Pending);

        return student;
    }

    [Fact]
    public async Task EnrolledPaidStudent_ListsAndDownloadsViaFilesEndpoint_WithAttachmentAndNosniffHeaders()
    {
        Guid cohortId;
        ApplicationUser student;
        Material material;
        byte[] expectedBytes;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fileStorage = sp.GetRequiredService<IFileStorage>();

            var (cohort, plan) = await SeedCohortAndPlanAsync(db);
            cohortId = cohort.Id;
            (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            (material, expectedBytes) = await SeedStoredMaterialAsync(db, fileStorage, cohort.Id);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(student.Id, student.Email!, Roles.Student));

        // 1. List cohort materials
        var listRes = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/materials");
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var paged = await listRes.Content.ReadFromJsonAsync<PagedResult<StudentMaterialDto>>();
        paged.Should().NotBeNull();
        paged!.TotalCount.Should().Be(1);
        var dto = paged.Items.Single();
        dto.Id.Should().Be(material.Id);
        dto.Title.Should().Be(material.Title);
        dto.Description.Should().Be(material.Description);
        dto.Type.Should().Be(material.Type);
        dto.FileName.Should().Be(material.OriginalFileName);
        dto.SizeBytes.Should().Be(material.SizeBytes);
        dto.Url.Should().Be($"/api/v1/files/{material.FileKey}");
        dto.CreatedAt.Should().Be(material.CreatedAt);

        // 2. Download via /api/v1/files
        var fileRes = await _client.GetAsync(dto.Url);
        fileRes.StatusCode.Should().Be(HttpStatusCode.OK);
        fileRes.Content.Headers.ContentType?.MediaType.Should().Be("application/pdf");
        fileRes.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
        fileRes.Headers.CacheControl?.NoStore.Should().BeTrue();
        fileRes.Content.Headers.ContentDisposition?.DispositionType.Should().Be("attachment");

        var actualBytes = await fileRes.Content.ReadAsByteArrayAsync();
        actualBytes.Should().Equal(expectedBytes);
    }

    [Fact]
    public async Task OverdueBeyondGrace_WithPaymentBlockOn_Returns403ForListAndDownload()
    {
        Guid cohortId;
        ApplicationUser overdueStudent;
        Material material;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fileStorage = sp.GetRequiredService<IFileStorage>();
            var fakeClock = sp.GetRequiredService<FakeDateTimeProvider>();

            var (cohort, plan) = await SeedCohortAndPlanAsync(db);
            cohortId = cohort.Id;
            (material, _) = await SeedStoredMaterialAsync(db, fileStorage, cohort.Id);

            var overdueDueDate = DateOnly.FromDateTime(fakeClock.UtcNow).AddDays(-10);
            overdueStudent = await SeedStudentWithOverdueOrSuspendedEnrollmentAsync(
                db, cohort, plan, EnrollmentStatus.Active, overdueDueDate);
        }

        await SetEnforcePaymentBlockAsync(true);
        try
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(overdueStudent.Id, overdueStudent.Email!, Roles.Student));

            var listRes = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/materials");
            listRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var problem = await listRes.Content.ReadFromJsonAsync<ProblemDetails>();
            problem!.Title.Should().Be("Access.PaymentOverdue");

            var fileRes = await _client.GetAsync($"/api/v1/files/{material.FileKey}");
            fileRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            await SetEnforcePaymentBlockAsync(false);
        }
    }

    [Fact]
    public async Task OverdueBeyondGrace_WithPaymentBlockOff_Returns200ForListAndDownload()
    {
        Guid cohortId;
        ApplicationUser overdueStudent;
        Material material;
        byte[] expectedBytes;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fileStorage = sp.GetRequiredService<IFileStorage>();
            var fakeClock = sp.GetRequiredService<FakeDateTimeProvider>();

            var (cohort, plan) = await SeedCohortAndPlanAsync(db);
            cohortId = cohort.Id;
            (material, expectedBytes) = await SeedStoredMaterialAsync(db, fileStorage, cohort.Id);

            var overdueDueDate = DateOnly.FromDateTime(fakeClock.UtcNow).AddDays(-10);
            overdueStudent = await SeedStudentWithOverdueOrSuspendedEnrollmentAsync(
                db, cohort, plan, EnrollmentStatus.Active, overdueDueDate);
        }

        await SetEnforcePaymentBlockAsync(false);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(overdueStudent.Id, overdueStudent.Email!, Roles.Student));

        var listRes = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/materials");
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var paged = await listRes.Content.ReadFromJsonAsync<PagedResult<StudentMaterialDto>>();
        paged!.Items.Should().ContainSingle(m => m.Id == material.Id);

        var fileRes = await _client.GetAsync($"/api/v1/files/{material.FileKey}");
        fileRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await fileRes.Content.ReadAsByteArrayAsync()).Should().Equal(expectedBytes);
    }

    [Fact]
    public async Task NotEnrolledAndSuspendedStudent_Return403ForListAndDownload()
    {
        Guid cohortId;
        ApplicationUser outsider;
        ApplicationUser suspendedStudent;
        Material material;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fileStorage = sp.GetRequiredService<IFileStorage>();
            var fakeClock = sp.GetRequiredService<FakeDateTimeProvider>();

            var (cohort, plan) = await SeedCohortAndPlanAsync(db);
            cohortId = cohort.Id;
            (material, _) = await SeedStoredMaterialAsync(db, fileStorage, cohort.Id);

            outsider = await EnrollmentTestData.SeedStudentUserAsync(db, $"outsider_{Guid.NewGuid():N}@eleven.academy");
            var futureDue = DateOnly.FromDateTime(fakeClock.UtcNow).AddDays(10);
            suspendedStudent = await SeedStudentWithOverdueOrSuspendedEnrollmentAsync(
                db, cohort, plan, EnrollmentStatus.Suspended, futureDue);
        }

        // 1. Not enrolled
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(outsider.Id, outsider.Email!, Roles.Student));

        var outsiderList = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/materials");
        outsiderList.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await outsiderList.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotEnrolled");

        var outsiderFile = await _client.GetAsync($"/api/v1/files/{material.FileKey}");
        outsiderFile.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Suspended
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(suspendedStudent.Id, suspendedStudent.Email!, Roles.Student));

        var suspendedList = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/materials");
        suspendedList.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await suspendedList.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotActive");

        var suspendedFile = await _client.GetAsync($"/api/v1/files/{material.FileKey}");
        suspendedFile.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task FileKeyOfAnotherCohortMaterial_Gives403ForStudentEnrolledElsewhere()
    {
        ApplicationUser studentA;
        Material materialB;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fileStorage = sp.GetRequiredService<IFileStorage>();

            var (cohortA, planA) = await SeedCohortAndPlanAsync(db);
            var (cohortB, _) = await SeedCohortAndPlanAsync(db);

            (studentA, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohortA.Id, planA.Id);
            (materialB, _) = await SeedStoredMaterialAsync(db, fileStorage, cohortB.Id, title: "Cohort B Secret");
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(studentA.Id, studentA.Email!, Roles.Student));

        var res = await _client.GetAsync($"/api/v1/files/{materialB.FileKey}");
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CohortInstructor_CanDownloadMaterial_OtherInstructorDenied()
    {
        ApplicationUser assignedInstructorUser;
        ApplicationUser otherInstructorUser;
        Material material;
        byte[] expectedBytes;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fileStorage = sp.GetRequiredService<IFileStorage>();

            var (cohort, _) = await SeedCohortAndPlanAsync(db);
            (assignedInstructorUser, var assignedInstructor) = await PortalTestData.CreateInstructorUserAsync(db);
            (otherInstructorUser, _) = await PortalTestData.CreateInstructorUserAsync(db);

            db.CourseInstructors.Add(new CourseInstructor
            {
                CourseId = cohort.CourseId,
                InstructorId = assignedInstructor.Id,
                DisplayOrder = 1,
                IsPrimary = true
            });
            await db.SaveChangesAsync();

            (material, expectedBytes) = await SeedStoredMaterialAsync(db, fileStorage, cohort.Id);
        }

        // Assigned instructor WITHOUT files.read.any downloads via rule
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(assignedInstructorUser.Id, assignedInstructorUser.Email!, Roles.Instructor, Permissions.MaterialsManage));

        var okRes = await _client.GetAsync($"/api/v1/files/{material.FileKey}");
        okRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await okRes.Content.ReadAsByteArrayAsync()).Should().Equal(expectedBytes);

        // Other course instructor denied
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(otherInstructorUser.Id, otherInstructorUser.Email!, Roles.Instructor, Permissions.MaterialsManage));

        var deniedRes = await _client.GetAsync($"/api/v1/files/{material.FileKey}");
        deniedRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeletedMaterial_FileIsNotServed_EvenWhenFileStillOnDisk()
    {
        ApplicationUser student;
        ApplicationUser instructorUser;
        string fileKey;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fileStorage = sp.GetRequiredService<IFileStorage>();

            var (cohort, plan) = await SeedCohortAndPlanAsync(db);
            (student, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);
            (instructorUser, var instructor) = await PortalTestData.CreateInstructorUserAsync(db);

            db.CourseInstructors.Add(new CourseInstructor
            {
                CourseId = cohort.CourseId,
                InstructorId = instructor.Id,
                DisplayOrder = 1
            });
            await db.SaveChangesAsync();

            var (material, _) = await SeedStoredMaterialAsync(db, fileStorage, cohort.Id);
            fileKey = material.FileKey;

            // Soft-delete Material row only (leaving file in storage to prove rule rejects deleted materials)
            material.IsDeleted = true;
            material.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            (await fileStorage.ExistsAsync(fileKey)).Should().BeTrue();
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(student.Id, student.Email!, Roles.Student));
        (await _client.GetAsync($"/api/v1/files/{fileKey}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUser.Id, instructorUser.Email!, Roles.Instructor, Permissions.MaterialsManage));
        (await _client.GetAsync($"/api/v1/files/{fileKey}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AnonymousUser_Returns401ForListAndDownload()
    {
        Guid cohortId;
        Material material;

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fileStorage = sp.GetRequiredService<IFileStorage>();

            var (cohort, _) = await SeedCohortAndPlanAsync(db);
            cohortId = cohort.Id;
            (material, _) = await SeedStoredMaterialAsync(db, fileStorage, cohort.Id);
        }

        _client.DefaultRequestHeaders.Authorization = null;

        var listRes = await _client.GetAsync($"/api/v1/me/cohorts/{cohortId}/materials");
        listRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var fileRes = await _client.GetAsync($"/api/v1/files/{material.FileKey}");
        fileRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
