using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Common.Interfaces;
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

namespace Eleven.Api.IntegrationTests.Assignments;

[Collection("IntegrationTests")]
public class AssignmentAttachmentsIntegrationTests(CustomWebApplicationFactory factory)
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

    private static async Task<(Cohort Cohort, PricingPlan Plan, Assignment Assignment, Guid InstructorUserId)> SeedAssignmentWithInstructorAsync(
        ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"aatt_c_{Guid.NewGuid():N}", isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(
            db, course.Id, code: $"AATT_{Guid.NewGuid():N}"[..14], status: CohortStatus.Open, capacity: 25);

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

        var (instructorUser, instructor) = await PortalTestData.CreateInstructorUserAsync(db);
        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });
        await db.SaveChangesAsync();

        var assignment = await PortalTestData.SeedAssignmentAsync(db, cohort.Id, title: "Assignment With Files");
        return (cohort, plan, assignment, instructorUser.Id);
    }

    private static MultipartFormDataContent CreateMultipartFile(byte[] bytes, string fileName, string contentType = "application/pdf")
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "File", fileName);
        return form;
    }

    private static string ExtractFileKey(string fileUrl)
    {
        const string prefix = "/api/v1/files/";
        return fileUrl.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? fileUrl[prefix.Length..]
            : fileUrl;
    }

    [Fact]
    public async Task UploadAndDelete_HappyPath_StoresThenRemovesFileFromStorage()
    {
        Guid assignmentId;
        Guid instructorUserId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            (_, _, var assignment, instructorUserId) = await SeedAssignmentWithInstructorAsync(db);
            assignmentId = assignment.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        var pdfBytes = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF"u8.ToArray();
        using var form = CreateMultipartFile(pdfBytes, "brief.pdf");
        var uploadRes = await _client.PostAsync($"/api/v1/instructor/assignments/{assignmentId}/attachments", form);
        uploadRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var dto = await uploadRes.Content.ReadFromJsonAsync<AssignmentAttachmentDto>();
        dto.Should().NotBeNull();
        dto!.OriginalFileName.Should().Be("brief.pdf");
        dto.SizeBytes.Should().Be(pdfBytes.Length);
        dto.FileUrl.Should().StartWith($"/api/v1/files/private/assignments/{assignmentId}/");

        var fileKey = ExtractFileKey(dto.FileUrl);
        using (var scope = _factory.Services.CreateScope())
        {
            var fileStorage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
            (await fileStorage.ExistsAsync(fileKey)).Should().BeTrue();
        }

        // Delete attachment
        var delRes = await _client.DeleteAsync($"/api/v1/instructor/assignments/{assignmentId}/attachments/{dto.Id}");
        delRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var entity = await db.AssignmentAttachments.IgnoreQueryFilters().FirstAsync(a => a.Id == dto.Id);
            entity.IsDeleted.Should().BeTrue();

            var fileStorage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
            (await fileStorage.ExistsAsync(fileKey)).Should().BeFalse();
        }
    }

    [Fact]
    public async Task Upload_WhenAtMaxFilesLimit_Returns409AssignmentTooManyAttachments()
    {
        Guid assignmentId;
        Guid instructorUserId;

        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Uploads:AssignmentAttachments:MaxFiles"] = "2"
                });
            });
        });

        var customClient = customFactory.CreateClient();
        using (var scope = customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            (_, _, var assignment, instructorUserId) = await SeedAssignmentWithInstructorAsync(db);
            assignmentId = assignment.Id;
        }

        customClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        var pdfBytes = "%PDF-1.7\n%%EOF"u8.ToArray();

        for (var i = 1; i <= 2; i++)
        {
            using var form = CreateMultipartFile(pdfBytes, $"file{i}.pdf");
            var res = await customClient.PostAsync($"/api/v1/instructor/assignments/{assignmentId}/attachments", form);
            res.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        // 3rd attachment exceeds MaxFiles=2 -> 409 Conflict Assignment.TooManyAttachments
        using var thirdForm = CreateMultipartFile(pdfBytes, "file3.pdf");
        var conflictRes = await customClient.PostAsync($"/api/v1/instructor/assignments/{assignmentId}/attachments", thirdForm);
        conflictRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var problem = await conflictRes.Content.ReadFromJsonAsync<ProblemDetails>();
        problem!.Title.Should().Be("Assignment.TooManyAttachments");
    }

    [Fact]
    public async Task Upload_BadExtensionAndContentMismatch_Rejected400AndNothingStored()
    {
        Guid assignmentId;
        Guid instructorUserId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            (_, _, var assignment, instructorUserId) = await SeedAssignmentWithInstructorAsync(db);
            assignmentId = assignment.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        using var badExtForm = CreateMultipartFile([0x4D, 0x5A], "bad.exe", "application/octet-stream");
        (await _client.PostAsync($"/api/v1/instructor/assignments/{assignmentId}/attachments", badExtForm))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var mismatchForm = CreateMultipartFile("<html>nope</html>"u8.ToArray(), "fake.pdf");
        (await _client.PostAsync($"/api/v1/instructor/assignments/{assignmentId}/attachments", mismatchForm))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var scope2 = _factory.Services.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<ElevenDbContext>();
        (await db2.AssignmentAttachments.IgnoreQueryFilters().CountAsync(a => a.AssignmentId == assignmentId)).Should().Be(0);
    }

    [Fact]
    public async Task FileAccess_EnrolledPaidStudentAndInstructorDownload_OverdueAndOtherCohortAndAnonBlocked()
    {
        Guid assignmentId;
        Guid instructorUserId;
        ApplicationUser paidStudent;
        ApplicationUser overdueStudent;
        ApplicationUser otherCohortStudent;
        ApplicationUser otherInstructorUser;
        string fileUrl;
        byte[] expectedBytes = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF"u8.ToArray();

        using (var scope = _factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<ElevenDbContext>();
            var fakeClock = sp.GetRequiredService<FakeDateTimeProvider>();

            var (cohort, plan, assignment, instId) = await SeedAssignmentWithInstructorAsync(db);
            assignmentId = assignment.Id;
            instructorUserId = instId;

            (paidStudent, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, cohort.Id, plan.Id);

            // Overdue student in same cohort
            var overdueEmail = $"overdue_{Guid.NewGuid():N}@eleven.academy";
            overdueStudent = await EnrollmentTestData.SeedStudentUserAsync(db, overdueEmail);
            var stuRole = await db.Roles.FirstAsync(r => r.Name == Roles.Student);
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = overdueStudent.Id, RoleId = stuRole.Id });
            await db.SaveChangesAsync();

            var overdueEnrollment = await EnrollmentTestData.SeedEnrollmentAsync(
                db, overdueStudent.Id, cohort.Id, plan.Id, EnrollmentStatus.Active);
            await EnrollmentTestData.SeedInstallmentAsync(
                db,
                overdueEnrollment.Id,
                sequence: 1,
                dueDate: DateOnly.FromDateTime(fakeClock.UtcNow).AddDays(-10),
                amount: 1000m,
                paidAmount: 0m,
                status: InstallmentStatus.Pending);

            // Student in another cohort
            var (otherCohort, otherPlan, _, _) = await SeedAssignmentWithInstructorAsync(db);
            (otherCohortStudent, _) = await PortalTestData.CreateStudentWithActivePaidEnrollmentAsync(db, otherCohort.Id, otherPlan.Id);

            // Another course's instructor
            (otherInstructorUser, _) = await PortalTestData.CreateInstructorUserAsync(db);
        }

        // Instructor uploads attachment
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));

        using var uploadForm = CreateMultipartFile(expectedBytes, "specs.pdf");
        var uploadRes = await _client.PostAsync($"/api/v1/instructor/assignments/{assignmentId}/attachments", uploadForm);
        uploadRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var dto = await uploadRes.Content.ReadFromJsonAsync<AssignmentAttachmentDto>();
        fileUrl = dto!.FileUrl;

        // 1. Enrolled paid student downloads -> 200
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(paidStudent.Id, paidStudent.Email!, Roles.Student));
        var studentRes = await _client.GetAsync(fileUrl);
        studentRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await studentRes.Content.ReadAsByteArrayAsync()).Should().Equal(expectedBytes);
        studentRes.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
        studentRes.Content.Headers.ContentDisposition?.DispositionType.Should().Be("attachment");

        // 2. Overdue student with EnforcePaymentBlock OFF (Correction C2) -> 200
        await SetEnforcePaymentBlockAsync(false);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(overdueStudent.Id, overdueStudent.Email!, Roles.Student));
        (await _client.GetAsync(fileUrl)).StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Overdue beyond grace with EnforcePaymentBlock ON -> 403
        await SetEnforcePaymentBlockAsync(true);
        try
        {
            (await _client.GetAsync(fileUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            await SetEnforcePaymentBlockAsync(false);
        }

        // 4. Another cohort's student -> 403
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(otherCohortStudent.Id, otherCohortStudent.Email!, Roles.Student));
        (await _client.GetAsync(fileUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 5. Cohort's instructor downloads (without files.read.any) -> 200
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.AssignmentsManage));
        var instDownload = await _client.GetAsync(fileUrl);
        instDownload.StatusCode.Should().Be(HttpStatusCode.OK);
        (await instDownload.Content.ReadAsByteArrayAsync()).Should().Equal(expectedBytes);

        // 6. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync(fileUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 7. Another instructor gets 403 Access.NotCohortInstructor on upload
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(otherInstructorUser.Id, otherInstructorUser.Email!, Roles.Instructor, Permissions.AssignmentsManage));
        using var hackForm = CreateMultipartFile(expectedBytes, "hack.pdf");
        var hackRes = await _client.PostAsync($"/api/v1/instructor/assignments/{assignmentId}/attachments", hackForm);
        hackRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await hackRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");
    }
}
