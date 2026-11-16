using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Courses;

[Collection("IntegrationTests")]
public class CourseThumbnailAndReorderIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

    private static readonly byte[] ValidPngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
        0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
        0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
        0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
        0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
        0x42, 0x60, 0x82
    ];

    private string GenerateJwt(string role, IEnumerable<string>? permissions = null)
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
            new(ClaimTypes.Email, $"{role.ToLowerInvariant()}@eleven.academy"),
            new(ClaimTypes.Role, role)
        };

        if (permissions is not null)
        {
            claims.AddRange(permissions.Select(p => new Claim("permission", p)));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<Guid> CreateTestCourseAsync(string adminToken, string? slugPrefix = null)
    {
        var prefix = slugPrefix ?? "course";
        var createPayload = new CreateCourseRequest(
            Slug: $"{prefix}-{Guid.NewGuid():N}",
            IsPublished: true,
            DisplayOrder: 1,
            Translations:
            [
                new CourseTranslationDto("ar", "دورة صور وترتيب", "وصف تفصيلي للدورة", "موجز", "مخرجات")
            ]);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/courses")
        {
            Content = JsonContent.Create(createPayload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<AdminCourseDto>();
        return created!.Id;
    }

    [Fact]
    public async Task CourseThumbnailAndReorder_NonAdmin_ReturnsForbidden()
    {
        var studentToken = GenerateJwt(Roles.Student);
        var dummyId = Guid.NewGuid();

        // 1. POST thumbnail -> 403
        var postReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/courses/{dummyId}/thumbnail");
        postReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var postRes = await _client.SendAsync(postReq);
        postRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. DELETE thumbnail -> 403
        var deleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/courses/{dummyId}/thumbnail");
        deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var deleteRes = await _client.SendAsync(deleteReq);
        deleteRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. PUT reorder -> 403
        var reorderReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/admin/courses/reorder")
        {
            Content = JsonContent.Create(new ReorderCoursesRequest(new[] { dummyId }))
        };
        reorderReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var reorderRes = await _client.SendAsync(reorderReq);
        reorderRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CourseThumbnail_Upload_AndAnonymousRetrieval_ThenDelete()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CoursesRead,
            Permissions.CoursesWrite,
            Permissions.CoursesDelete
        ]);

        var courseId = await CreateTestCourseAsync(adminToken);

        // 1. Upload valid PNG thumbnail
        using var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(ValidPngBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(fileContent, "File", "thumbnail.png");

        var uploadReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/courses/{courseId}/thumbnail")
        {
            Content = content
        };
        uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var uploadRes = await _client.SendAsync(uploadReq);
        uploadRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await uploadRes.Content.ReadFromJsonAsync<AdminCourseDto>();
        updated.Should().NotBeNull();
        updated!.ThumbnailKey.Should().NotBeNullOrWhiteSpace();
        updated.ThumbnailKey.Should().StartWith("public/courses/");
        updated.ThumbnailUrl.Should().Be($"/api/v1/files/{updated.ThumbnailKey}");

        var thumbnailKey = updated.ThumbnailKey!;

        // 2. Anonymous retrieval via /api/v1/files/{key}
        var fileRes = await _client.GetAsync($"/api/v1/files/{thumbnailKey}");
        fileRes.StatusCode.Should().Be(HttpStatusCode.OK);
        fileRes.Content.Headers.ContentType?.MediaType.Should().Be("image/png");

        // 3. Delete thumbnail
        var deleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/courses/{courseId}/thumbnail");
        deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deleteRes = await _client.SendAsync(deleteReq);
        deleteRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 4. Verify file was deleted from storage (returns 404)
        var fileDeletedRes = await _client.GetAsync($"/api/v1/files/{thumbnailKey}");
        fileDeletedRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CourseThumbnail_SvgAndNonImage_Rejected()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.CoursesRead, Permissions.CoursesWrite]);
        var courseId = await CreateTestCourseAsync(adminToken);

        // 1. Reject SVG
        using (var svgContent = new MultipartFormDataContent())
        {
            var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><circle r=\"50\"/></svg>");
            var svgFile = new ByteArrayContent(svgBytes);
            svgFile.Headers.ContentType = new MediaTypeHeaderValue("image/svg+xml");
            svgContent.Add(svgFile, "File", "vector.svg");

            var svgReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/courses/{courseId}/thumbnail")
            {
                Content = svgContent
            };
            svgReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var svgRes = await _client.SendAsync(svgReq);
            svgRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        // 2. Reject Text file
        using (var txtContent = new MultipartFormDataContent())
        {
            var txtBytes = Encoding.UTF8.GetBytes("Not an image file");
            var txtFile = new ByteArrayContent(txtBytes);
            txtFile.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
            txtContent.Add(txtFile, "File", "test.txt");

            var txtReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/courses/{courseId}/thumbnail")
            {
                Content = txtContent
            };
            txtReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var txtRes = await _client.SendAsync(txtReq);
            txtRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task CourseThumbnail_Replace_DeletesOldFile()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.CoursesRead, Permissions.CoursesWrite]);
        var courseId = await CreateTestCourseAsync(adminToken);

        // 1. Upload first thumbnail
        string firstKey;
        using (var content1 = new MultipartFormDataContent())
        {
            var fileContent1 = new ByteArrayContent(ValidPngBytes);
            fileContent1.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content1.Add(fileContent1, "File", "thumb1.png");

            var req1 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/courses/{courseId}/thumbnail")
            {
                Content = content1
            };
            req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var res1 = await _client.SendAsync(req1);
            res1.StatusCode.Should().Be(HttpStatusCode.OK);
            var dto1 = await res1.Content.ReadFromJsonAsync<AdminCourseDto>();
            firstKey = dto1!.ThumbnailKey!;
        }

        // Verify first file is accessible
        var checkFirstRes = await _client.GetAsync($"/api/v1/files/{firstKey}");
        checkFirstRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Replace with second thumbnail
        string secondKey;
        using (var content2 = new MultipartFormDataContent())
        {
            var fileContent2 = new ByteArrayContent(ValidPngBytes);
            fileContent2.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content2.Add(fileContent2, "File", "thumb2.png");

            var req2 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/courses/{courseId}/thumbnail")
            {
                Content = content2
            };
            req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var res2 = await _client.SendAsync(req2);
            res2.StatusCode.Should().Be(HttpStatusCode.OK);
            var dto2 = await res2.Content.ReadFromJsonAsync<AdminCourseDto>();
            secondKey = dto2!.ThumbnailKey!;
        }

        secondKey.Should().NotBe(firstKey);

        // 3. New file is accessible
        var checkSecondRes = await _client.GetAsync($"/api/v1/files/{secondKey}");
        checkSecondRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 4. Old file was deleted
        var checkOldDeleted = await _client.GetAsync($"/api/v1/files/{firstKey}");
        checkOldDeleted.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CourseOrder_Reorder_ChangesOrder_AndValidatesMissingOrDuplicateIds()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.CoursesRead, Permissions.CoursesWrite]);

        var courseA = await CreateTestCourseAsync(adminToken, "reorder-a");
        var courseB = await CreateTestCourseAsync(adminToken, "reorder-b");

        // Fetch all current courses across all pages to ensure exact scope match
        var allCourseIds = new List<Guid>();
        var page = 1;
        while (true)
        {
            var getReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/courses?page={page}&pageSize=100");
            getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var getRes = await _client.SendAsync(getReq);
            getRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var pageResult = await getRes.Content.ReadFromJsonAsync<PagedResult<AdminCourseDto>>();
            allCourseIds.AddRange(pageResult!.Items.Select(c => c.Id));

            if (allCourseIds.Count >= pageResult.TotalCount || pageResult.Items.Count == 0)
            {
                break;
            }

            page++;
        }

        // Place Course B first, then Course A, then the rest
        var orderedIds = new List<Guid> { courseB, courseA };
        orderedIds.AddRange(allCourseIds.Where(id => id != courseA && id != courseB).Distinct());

        // 1. Successful reorder
        var reorderReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/admin/courses/reorder")
        {
            Content = JsonContent.Create(new ReorderCoursesRequest(orderedIds))
        };
        reorderReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var reorderRes = await _client.SendAsync(reorderReq);
        reorderRes.StatusCode.Should().Be(HttpStatusCode.OK, because: await reorderRes.Content.ReadAsStringAsync());

        var reordered = await reorderRes.Content.ReadFromJsonAsync<IReadOnlyList<AdminCourseDto>>();
        reordered.Should().NotBeNull();
        var indexB = reordered!.ToList().FindIndex(c => c.Id == courseB);
        var indexA = reordered!.ToList().FindIndex(c => c.Id == courseA);
        indexB.Should().BeLessThan(indexA);

        // 2. Duplicate IDs rejected -> 400
        var duplicatePayload = new ReorderCoursesRequest(new[] { courseA, courseA });
        var dupReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/admin/courses/reorder")
        {
            Content = JsonContent.Create(duplicatePayload)
        };
        dupReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var dupRes = await _client.SendAsync(dupReq);
        dupRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 3. Missing IDs rejected -> 400
        var missingPayload = new ReorderCoursesRequest(new[] { courseA });
        var missingReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/admin/courses/reorder")
        {
            Content = JsonContent.Create(missingPayload)
        };
        missingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var missingRes = await _client.SendAsync(missingReq);
        missingRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}

