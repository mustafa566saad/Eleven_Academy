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

public class AdminCoursesIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();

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

    [Fact]
    public async Task AdminCourses_WithoutAuthentication_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/v1/admin/courses");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminCourses_StudentUser_ReturnsForbidden()
    {
        var studentToken = GenerateJwt(Roles.Student);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/courses");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminCourses_Crud_CreatesRetrievesUpdatesAndDeletesCourse()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CoursesRead,
            Permissions.CoursesWrite,
            Permissions.CoursesDelete
        ]);

        var uniqueSlug = $"test-course-{Guid.NewGuid():N}";

        // 1. Create Course
        var createPayload = new CreateCourseRequest(
            Slug: uniqueSlug,
            IsPublished: true,
            DisplayOrder: 1,
            Translations:
            [
                new CourseTranslationDto("ar", "دورة البرمجة بلغة سي شارب", "شرح شامل للغة سي شارب والبرمجة كائنية التوجه", "موجز عربي", "أساسيات وتطبيقات"),
                new CourseTranslationDto("en", "C# Programming Course", "Comprehensive guide to C# and OOP", "English summary", "Basics and applications")
            ]);

        var createReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/courses")
        {
            Content = JsonContent.Create(createPayload)
        };
        createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createRes = await _client.SendAsync(createReq);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createRes.Content.ReadFromJsonAsync<AdminCourseDto>();
        created.Should().NotBeNull();
        created!.Id.Should().NotBeEmpty();
        created.Slug.Should().Be(uniqueSlug);
        created.DisplayOrder.Should().Be(1);
        created.IsPublished.Should().BeTrue();
        created.Translations.Should().HaveCount(2);

        var courseId = created.Id;

        // 2. Get By ID
        var getReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/courses/{courseId}");
        getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var getRes = await _client.SendAsync(getReq);
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await getRes.Content.ReadFromJsonAsync<AdminCourseDto>();
        fetched!.Id.Should().Be(courseId);
        fetched.Slug.Should().Be(uniqueSlug);

        // 3. Update Course
        var updatedSlug = $"{uniqueSlug}-updated";
        var updatePayload = new UpdateCourseRequest(
            Slug: updatedSlug,
            IsPublished: false,
            DisplayOrder: 10,
            Translations:
            [
                new CourseTranslationDto("ar", "دورة البرمجة بلغة سي شارب المحدثة", "وصف محدث", "موجز محدث", "مخرجات محدثة"),
                new CourseTranslationDto("en", "Updated C# Programming Course", "Updated description", "Updated summary", "Updated outcomes")
            ]);

        var updateReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{courseId}")
        {
            Content = JsonContent.Create(updatePayload)
        };
        updateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var updateRes = await _client.SendAsync(updateReq);
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateRes.Content.ReadFromJsonAsync<AdminCourseDto>();
        updated!.Slug.Should().Be(updatedSlug);
        updated.DisplayOrder.Should().Be(10);
        updated.IsPublished.Should().BeFalse();
        updated.Translations.First(t => t.LanguageCode == "ar").Title.Should().Be("دورة البرمجة بلغة سي شارب المحدثة");

        // 4. Delete Course
        var deleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/courses/{courseId}");
        deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var deleteRes = await _client.SendAsync(deleteReq);
        deleteRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 5. Subsequent GET returns 404
        var verifyGetReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/courses/{courseId}");
        verifyGetReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var verifyGetRes = await _client.SendAsync(verifyGetReq);
        verifyGetRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AdminCourses_Create_WithOnlyArabic_FallsBackEnglishToArabic()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.CoursesRead, Permissions.CoursesWrite]);
        var uniqueSlug = $"ar-fallback-{Guid.NewGuid():N}";

        var payload = new CreateCourseRequest(
            Slug: uniqueSlug,
            IsPublished: true,
            DisplayOrder: null,
            Translations:
            [
                new CourseTranslationDto("ar", "دورة لغة بايثون", "تعلم بايثون من الصفر حتى الاحتراف", "موجز بايثون", "مخرجات بايثون")
            ]);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/courses")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await response.Content.ReadFromJsonAsync<AdminCourseDto>();
        created.Should().NotBeNull();
        created!.Translations.Should().HaveCount(2);

        var enTranslation = created.Translations.First(t => t.LanguageCode == "en");
        enTranslation.Title.Should().Be("دورة لغة بايثون");
        enTranslation.Description.Should().Be("تعلم بايثون من الصفر حتى الاحتراف");
    }

    [Fact]
    public async Task AdminCourses_Create_MissingArabic_ReturnsBadRequest()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.CoursesWrite]);

        var payload = new CreateCourseRequest(
            Slug: $"invalid-course-{Guid.NewGuid():N}",
            IsPublished: true,
            DisplayOrder: 1,
            Translations:
            [
                new CourseTranslationDto("en", "English only course", "English description")
            ]);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/courses")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
    }

    [Fact]
    public async Task AdminCourses_Create_DuplicateSlug_ReturnsConflict()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.CoursesWrite]);
        var duplicateSlug = $"duplicate-slug-{Guid.NewGuid():N}";

        var payload1 = new CreateCourseRequest(
            Slug: duplicateSlug,
            IsPublished: true,
            DisplayOrder: 1,
            Translations:
            [
                new CourseTranslationDto("ar", "الدورة الأولى", "وصف الدورة الأولى")
            ]);

        var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/courses")
        {
            Content = JsonContent.Create(payload1)
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var res1 = await _client.SendAsync(req1);
        res1.StatusCode.Should().Be(HttpStatusCode.Created);

        // Attempt second course with exact same slug
        var payload2 = new CreateCourseRequest(
            Slug: duplicateSlug,
            IsPublished: true,
            DisplayOrder: 2,
            Translations:
            [
                new CourseTranslationDto("ar", "الدورة الثانية", "وصف الدورة الثانية")
            ]);

        var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/courses")
        {
            Content = JsonContent.Create(payload2)
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var res2 = await _client.SendAsync(req2);
        res2.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}

