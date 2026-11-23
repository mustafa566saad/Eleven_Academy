using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Materials.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Materials;

[Collection("IntegrationTests")]
public class InstructorMaterialsIntegrationTests(CustomWebApplicationFactory factory)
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

    private async Task<(Guid CohortId, Guid InstructorUserId)> SeedCohortWithAssignedInstructorAsync(ElevenDbContext db)
    {
        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"mat_c_{Guid.NewGuid():N}", isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"MCOH_{Guid.NewGuid():N}");
        var (user, instructor) = await PortalTestData.CreateInstructorUserAsync(db);

        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });
        await db.SaveChangesAsync();

        return (cohort.Id, user.Id);
    }

    private static MultipartFormDataContent CreateMultipartMaterial(
        string? title,
        string? description,
        MaterialType type,
        byte[]? fileBytes,
        string? fileName,
        string contentType = "application/pdf")
    {
        var form = new MultipartFormDataContent();
        if (title is not null)
        {
            form.Add(new StringContent(title), "Title");
        }
        if (description is not null)
        {
            form.Add(new StringContent(description), "Description");
        }
        form.Add(new StringContent(((int)type).ToString()), "Type");

        if (fileBytes is not null && fileName is not null)
        {
            var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(fileContent, "File", fileName);
        }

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
    public async Task PdfUpload_HappyPath_AndGetListOrderedByDisplayOrderThenCreatedAt()
    {
        Guid cohortId;
        Guid instructorUserId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            (cohortId, instructorUserId) = await SeedCohortWithAssignedInstructorAsync(db);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.MaterialsManage));

        var pdfBytes = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF"u8.ToArray();

        using var form1 = CreateMultipartMaterial("Week 1 Slides", "Intro deck", MaterialType.Presentation, pdfBytes, "week1.pdf");
        var res1 = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", form1);
        res1.StatusCode.Should().Be(HttpStatusCode.Created);

        var dto1 = await res1.Content.ReadFromJsonAsync<MaterialDto>();
        dto1.Should().NotBeNull();
        dto1!.CohortId.Should().Be(cohortId);
        dto1.Title.Should().Be("Week 1 Slides");
        dto1.Type.Should().Be(MaterialType.Presentation);
        dto1.OriginalFileName.Should().Be("week1.pdf");
        dto1.SizeBytes.Should().Be(pdfBytes.Length);
        dto1.DisplayOrder.Should().Be(1);
        dto1.FileUrl.Should().StartWith($"/api/v1/files/private/materials/{cohortId}/");
        dto1.FileUrl.Should().EndWith(".pdf");

        using (var scope = _factory.Services.CreateScope())
        {
            var fileStorage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
            (await fileStorage.ExistsAsync(ExtractFileKey(dto1.FileUrl))).Should().BeTrue();
        }

        // Seed two more items sharing DisplayOrder = 1 to also verify CreatedAt tie-break ordering
        using var form2 = CreateMultipartMaterial("Week 2 Handout", null, MaterialType.Document, pdfBytes, "week2.pdf");
        var res2 = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", form2);
        res2.StatusCode.Should().Be(HttpStatusCode.Created);
        var dto2 = await res2.Content.ReadFromJsonAsync<MaterialDto>();

        var listRes = await _client.GetAsync($"/api/v1/instructor/cohorts/{cohortId}/materials?page=1&pageSize=10");
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var paged = await listRes.Content.ReadFromJsonAsync<PagedResult<MaterialDto>>();
        paged.Should().NotBeNull();
        paged!.TotalCount.Should().Be(2);
        paged.Items.Select(x => x.Id).Should().ContainInOrder(dto1.Id, dto2!.Id);
    }

    [Fact]
    public async Task Upload_DisallowedExtensionAndContentMismatch_Return400AndStoreNothing()
    {
        Guid cohortId;
        Guid instructorUserId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            (cohortId, instructorUserId) = await SeedCohortWithAssignedInstructorAsync(db);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.MaterialsManage));

        // 1. Disallowed extension (.exe)
        using var exeForm = CreateMultipartMaterial("Bad Binary", null, MaterialType.Other, [0x4D, 0x5A], "tool.exe", "application/octet-stream");
        var exeRes = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", exeForm);
        exeRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 2. HTML renamed to .pdf (content mismatch)
        var fakePdfBytes = "<html><body>not a pdf</body></html>"u8.ToArray();
        using var mismatchForm = CreateMultipartMaterial("Fake Pdf", null, MaterialType.Document, fakePdfBytes, "fake.pdf");
        var mismatchRes = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", mismatchForm);
        mismatchRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var count = await db.Materials.IgnoreQueryFilters().CountAsync(m => m.CohortId == cohortId);
            count.Should().Be(0);
        }
    }

    [Fact]
    public async Task Upload_OversizeFile_Returns400AndStoresNothing()
    {
        var isolatedRoot = Path.Combine(Path.GetTempPath(), $"ElevenMatOversize_{Guid.NewGuid():N}");
        Directory.CreateDirectory(isolatedRoot);

        try
        {
            using var customFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Uploads:Materials:MaxBytes"] = "1024",
                        ["FileStorage:RootPath"] = isolatedRoot
                    });
                });
            });

            var customClient = customFactory.CreateClient();
            Guid cohortId;
            Guid instructorUserId;
            using (var scope = customFactory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
                (cohortId, instructorUserId) = await SeedCohortWithAssignedInstructorAsync(db);
            }

            customClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.MaterialsManage));

            var oversizedPdf = new byte[2048];
            "%PDF-1.7\n"u8.CopyTo(oversizedPdf);
            using var form = CreateMultipartMaterial("Oversize PDF", null, MaterialType.Document, oversizedPdf, "huge.pdf");
            var res = await customClient.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", form);

            res.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            using (var scope = customFactory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
                (await db.Materials.IgnoreQueryFilters().CountAsync(m => m.CohortId == cohortId)).Should().Be(0);
            }

            Directory.GetFiles(isolatedRoot, "*", SearchOption.AllDirectories).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(isolatedRoot))
            {
                try { Directory.Delete(isolatedRoot, recursive: true); } catch { }
            }
        }
    }

    [Fact]
    public async Task AuthorizationAndOwnership_EnforcedAcrossEndpoints()
    {
        Guid cohortId;
        Guid otherInstructorUserId;
        Guid studentUserId;
        Guid seededMaterialId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            (cohortId, _) = await SeedCohortWithAssignedInstructorAsync(db);
            var (otherUser, _) = await PortalTestData.CreateInstructorUserAsync(db);
            otherInstructorUserId = otherUser.Id;
            var student = await EnrollmentTestData.SeedStudentUserAsync(db, $"stu_{Guid.NewGuid():N}@eleven.academy");
            studentUserId = student.Id;
            var mat = await PortalTestData.SeedMaterialAsync(db, cohortId);
            seededMaterialId = mat.Id;
        }

        var pdfBytes = "%PDF-1.7\n%%EOF"u8.ToArray();

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        var anonRes = await _client.GetAsync($"/api/v1/instructor/cohorts/{cohortId}/materials");
        anonRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Student -> 403
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(studentUserId, "stu@eleven.academy", Roles.Student));
        var studentRes = await _client.GetAsync($"/api/v1/instructor/cohorts/{cohortId}/materials");
        studentRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Another instructor (has materials.manage, NOT assigned to this course) -> 403 Access.NotCohortInstructor
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(otherInstructorUserId, "other@eleven.academy", Roles.Instructor, Permissions.MaterialsManage));

        using var postForm = CreateMultipartMaterial("Blocked", null, MaterialType.Document, pdfBytes, "blocked.pdf");
        var postBlocked = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", postForm);
        postBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var postProblem = await postBlocked.Content.ReadFromJsonAsync<ProblemDetails>();
        postProblem!.Title.Should().Be("Access.NotCohortInstructor");

        var getBlocked = await _client.GetAsync($"/api/v1/instructor/cohorts/{cohortId}/materials");
        getBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await getBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        var putBlocked = await _client.PutAsJsonAsync(
            $"/api/v1/instructor/materials/{seededMaterialId}",
            new UpdateMaterialRequest("Hack", null, MaterialType.Document, 1));
        putBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await putBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        var delBlocked = await _client.DeleteAsync($"/api/v1/instructor/materials/{seededMaterialId}");
        delBlocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await delBlocked.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        // 4. Admin with materials.manage + cohorts.access.any succeeds
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.MaterialsManage, Permissions.CohortsAccessAny));

        using var adminForm = CreateMultipartMaterial("Admin Uploaded", "Admin note", MaterialType.Video, pdfBytes, "admin.pdf");
        var adminPost = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", adminForm);
        adminPost.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task UpdateMetadata_UpdatesFieldsAndLeavesStoredFileUntouched()
    {
        Guid cohortId;
        Guid instructorUserId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            (cohortId, instructorUserId) = await SeedCohortWithAssignedInstructorAsync(db);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.MaterialsManage));

        var pdfBytes = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF"u8.ToArray();
        using var form = CreateMultipartMaterial("Original Title", "Old desc", MaterialType.Document, pdfBytes, "notes.pdf");
        var createRes = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", form);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createRes.Content.ReadFromJsonAsync<MaterialDto>();

        var updateRes = await _client.PutAsJsonAsync(
            $"/api/v1/instructor/materials/{created!.Id}",
            new UpdateMaterialRequest("Updated Title", "New desc", MaterialType.Presentation, 5));
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateRes.Content.ReadFromJsonAsync<MaterialDto>();

        updated!.Title.Should().Be("Updated Title");
        updated.Description.Should().Be("New desc");
        updated.Type.Should().Be(MaterialType.Presentation);
        updated.DisplayOrder.Should().Be(5);
        updated.FileUrl.Should().Be(created.FileUrl);
        updated.OriginalFileName.Should().Be(created.OriginalFileName);
        updated.SizeBytes.Should().Be(created.SizeBytes);

        using var scope2 = _factory.Services.CreateScope();
        var fileStorage = scope2.ServiceProvider.GetRequiredService<IFileStorage>();
        var key = ExtractFileKey(updated.FileUrl);
        (await fileStorage.ExistsAsync(key)).Should().BeTrue();
        await using var storedStream = await fileStorage.OpenReadAsync(key);
        using var ms = new MemoryStream();
        await storedStream.CopyToAsync(ms);
        ms.ToArray().Should().Equal(pdfBytes);
    }

    [Fact]
    public async Task Delete_SoftDeletesInDbAndRemovesStoredFile()
    {
        Guid cohortId;
        Guid instructorUserId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            (cohortId, instructorUserId) = await SeedCohortWithAssignedInstructorAsync(db);
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.MaterialsManage));

        var pdfBytes = "%PDF-1.7\n%%EOF"u8.ToArray();
        using var form = CreateMultipartMaterial("To Delete", null, MaterialType.Document, pdfBytes, "del.pdf");
        var createRes = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", form);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createRes.Content.ReadFromJsonAsync<MaterialDto>();
        var fileKey = ExtractFileKey(created!.FileUrl);

        var delRes = await _client.DeleteAsync($"/api/v1/instructor/materials/{created.Id}");
        delRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var entity = await db.Materials.IgnoreQueryFilters().FirstOrDefaultAsync(m => m.Id == created.Id);
            entity.Should().NotBeNull();
            entity!.IsDeleted.Should().BeTrue();
            entity.DeletedAt.Should().NotBeNull();

            var fileStorage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
            (await fileStorage.ExistsAsync(fileKey)).Should().BeFalse();
        }
    }

    [Fact]
    public async Task ValidationErrors_Return400WithErrorsDictionary()
    {
        Guid cohortId;
        Guid instructorUserId;
        Guid existingMaterialId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            (cohortId, instructorUserId) = await SeedCohortWithAssignedInstructorAsync(db);
            existingMaterialId = (await PortalTestData.SeedMaterialAsync(db, cohortId)).Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(instructorUserId, "inst@eleven.academy", Roles.Instructor, Permissions.MaterialsManage));

        // 1. POST missing Title and File -> 400 ValidationProblemDetails dictionary
        using var invalidPost = CreateMultipartMaterial("", null, MaterialType.Document, null, null);
        var postRes = await _client.PostAsync($"/api/v1/instructor/cohorts/{cohortId}/materials", invalidPost);
        postRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var postProblem = await postRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        postProblem.Should().NotBeNull();
        postProblem!.Errors.Should().ContainKey("Title");
        postProblem.Errors.Should().ContainKey("File");

        // 2. PUT blank Title and negative DisplayOrder -> 400 ValidationProblemDetails dictionary
        var putRes = await _client.PutAsJsonAsync(
            $"/api/v1/instructor/materials/{existingMaterialId}",
            new UpdateMaterialRequest("", null, MaterialType.Document, -1));
        putRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var putProblem = await putRes.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        putProblem.Should().NotBeNull();
        putProblem!.Errors.Should().ContainKey("Title");
        putProblem.Errors.Should().ContainKey("DisplayOrder");
    }
}
