using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Application.Courses.DTOs;
using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Courses;

public class PublicCoursesIntegrationTests(CustomWebApplicationFactory factory)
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

    private async Task<Guid> CreateCourseAsync(
        string adminToken,
        string slug,
        bool isPublished,
        IReadOnlyList<CourseTranslationDto> translations)
    {
        var createPayload = new CreateCourseRequest(
            Slug: slug,
            IsPublished: isPublished,
            DisplayOrder: 1,
            Translations: translations);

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

    private async Task<Guid> CreateInstructorAsync(string adminToken, bool isActive, string nameAr, string? nameEn = null)
    {
        var translations = new List<InstructorTranslationDto>
        {
            new("ar", nameAr, "سيرة", "تخصص")
        };
        if (!string.IsNullOrWhiteSpace(nameEn))
        {
            translations.Add(new("en", nameEn, "Bio", "Specialization"));
        }

        var payload = new CreateInstructorRequest(
            UserId: null,
            DisplayOrder: 1,
            IsActive: isActive,
            Translations: translations);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<AdminInstructorDto>();
        return created!.Id;
    }

    private async Task AssignInstructorsAsync(string adminToken, Guid courseId, IReadOnlyList<Guid> instructorIds)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{courseId}/instructors")
        {
            Content = JsonContent.Create(instructorIds)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task PublicCourses_LanguageSwitchingAndFallback()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.CoursesWrite]);

        // Course 1: Both Arabic and English
        var slug1 = $"pub-lang-both-{Guid.NewGuid():N}";
        var course1Id = await CreateCourseAsync(adminToken, slug1, true,
        [
            new CourseTranslationDto("ar", "دورة الذكاء الاصطناعي", "وصف عربي", "موجز عربي"),
            new CourseTranslationDto("en", "Artificial Intelligence Course", "English desc", "English summary")
        ]);

        // Course 2: Arabic only (English fallback to Arabic)
        var slug2 = $"pub-lang-ar-only-{Guid.NewGuid():N}";
        var course2Id = await CreateCourseAsync(adminToken, slug2, true,
        [
            new CourseTranslationDto("ar", "دورة الحوسبة السحابية", "وصف عربي فقط", "موجز عربي فقط")
        ]);

        // 1. Query with ?lang=ar
        var resAr = await _client.GetAsync($"/api/v1/courses?slug={slug1}&lang=ar");
        resAr.StatusCode.Should().Be(HttpStatusCode.OK);
        var pageAr = await resAr.Content.ReadFromJsonAsync<PagedResult<CourseDto>>();
        pageAr!.Items.Should().ContainSingle();
        pageAr.Items[0].Title.Should().Be("دورة الذكاء الاصطناعي");

        // 2. Query with ?lang=en (course 1 should have English title)
        var resEn1 = await _client.GetAsync($"/api/v1/courses?slug={slug1}&lang=en");
        resEn1.StatusCode.Should().Be(HttpStatusCode.OK);
        var pageEn1 = await resEn1.Content.ReadFromJsonAsync<PagedResult<CourseDto>>();
        pageEn1!.Items.Should().ContainSingle();
        pageEn1.Items[0].Title.Should().Be("Artificial Intelligence Course");

        // 3. Query with ?lang=en for course 2 (should fallback to Arabic)
        var resEn2 = await _client.GetAsync($"/api/v1/courses?slug={slug2}&lang=en");
        resEn2.StatusCode.Should().Be(HttpStatusCode.OK);
        var pageEn2 = await resEn2.Content.ReadFromJsonAsync<PagedResult<CourseDto>>();
        pageEn2!.Items.Should().ContainSingle();
        pageEn2.Items[0].Title.Should().Be("دورة الحوسبة السحابية");
    }

    [Fact]
    public async Task PublicCourses_Filters_Q_InstructorId_Slug()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CoursesWrite,
            Permissions.InstructorsWrite
        ]);

        var inst1 = await CreateInstructorAsync(adminToken, true, "د. محمد حسام");
        var inst2 = await CreateInstructorAsync(adminToken, true, "د. سارة عادل");

        var slugA = $"filter-ml-{Guid.NewGuid():N}";
        var courseAId = await CreateCourseAsync(adminToken, slugA, true,
        [
            new CourseTranslationDto("ar", "دورة تعلم الآلة المتقدم", "وصف تفصيلي لتعلم الآلة")
        ]);
        await AssignInstructorsAsync(adminToken, courseAId, [inst1]);

        var slugB = $"filter-web-{Guid.NewGuid():N}";
        var courseBId = await CreateCourseAsync(adminToken, slugB, true,
        [
            new CourseTranslationDto("ar", "دورة تطوير تطبيقات الويب", "وصف تفصيلي لتطوير الويب")
        ]);
        await AssignInstructorsAsync(adminToken, courseBId, [inst2]);

        // Filter by q
        var resQ = await _client.GetAsync("/api/v1/courses?q=الآلة");
        resQ.StatusCode.Should().Be(HttpStatusCode.OK);
        var pageQ = await resQ.Content.ReadFromJsonAsync<PagedResult<CourseDto>>();
        pageQ!.Items.Should().Contain(c => c.Id == courseAId);
        pageQ.Items.Should().NotContain(c => c.Id == courseBId);

        // Filter by instructorId
        var resInst = await _client.GetAsync($"/api/v1/courses?instructorId={inst2}");
        resInst.StatusCode.Should().Be(HttpStatusCode.OK);
        var pageInst = await resInst.Content.ReadFromJsonAsync<PagedResult<CourseDto>>();
        pageInst!.Items.Should().Contain(c => c.Id == courseBId);
        pageInst.Items.Should().NotContain(c => c.Id == courseAId);

        // Filter by slug
        var resSlug = await _client.GetAsync($"/api/v1/courses?slug={slugA}");
        resSlug.StatusCode.Should().Be(HttpStatusCode.OK);
        var pageSlug = await resSlug.Content.ReadFromJsonAsync<PagedResult<CourseDto>>();
        pageSlug!.Items.Should().ContainSingle(c => c.Id == courseAId);
    }

    [Fact]
    public async Task PublicCourses_PageSize101_Rejected()
    {
        var response = await _client.GetAsync("/api/v1/courses?pageSize=101");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
    }

    [Fact]
    public async Task PublicCourses_UnpublishedAndDeleted_AreHidden()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.CoursesWrite, Permissions.CoursesDelete]);

        var pubSlug = $"pub-vis-{Guid.NewGuid():N}";
        var unpubSlug = $"unpub-vis-{Guid.NewGuid():N}";
        var delSlug = $"del-vis-{Guid.NewGuid():N}";

        var pubId = await CreateCourseAsync(adminToken, pubSlug, true,
            [new CourseTranslationDto("ar", "دورة منشورة", "وصف")]);

        var unpubId = await CreateCourseAsync(adminToken, unpubSlug, false,
            [new CourseTranslationDto("ar", "دورة غير منشورة", "وصف")]);

        var delId = await CreateCourseAsync(adminToken, delSlug, true,
            [new CourseTranslationDto("ar", "دورة ستحذف", "وصف")]);

        // Delete the third course
        var delReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/courses/{delId}");
        delReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var delRes = await _client.SendAsync(delReq);
        delRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // List endpoint
        var listRes = await _client.GetAsync("/api/v1/courses?pageSize=100");
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var listPage = await listRes.Content.ReadFromJsonAsync<PagedResult<CourseDto>>();
        listPage!.Items.Should().Contain(c => c.Id == pubId);
        listPage.Items.Should().NotContain(c => c.Id == unpubId);
        listPage.Items.Should().NotContain(c => c.Id == delId);

        // Detail endpoint
        var getUnpubRes = await _client.GetAsync($"/api/v1/courses/{unpubId}");
        getUnpubRes.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var getDelRes = await _client.GetAsync($"/api/v1/courses/{delId}");
        getDelRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PublicCourses_InactiveInstructor_IsHiddenFromCourseDetail()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CoursesWrite,
            Permissions.InstructorsWrite
        ]);

        var activeInst = await CreateInstructorAsync(adminToken, true, "أستاذ نشط");
        var inactiveInst = await CreateInstructorAsync(adminToken, false, "أستاذ غير نشط");

        var courseId = await CreateCourseAsync(adminToken, $"pub-detail-inst-{Guid.NewGuid():N}", true,
            [new CourseTranslationDto("ar", "دورة بتفاصيل المدربين", "وصف تفصيلي")]);

        // Assign both (via direct assignment before setting inactive, or assign active then inactive)
        // Since assign endpoint validates active, let's assign active first, or test that inactive instructors in DB are filtered out
        // Let's create an instructor as active, assign to course, then update instructor to inactive
        var instToDeactivate = await CreateInstructorAsync(adminToken, true, "أستاذ سيتم تعطيله");
        await AssignInstructorsAsync(adminToken, courseId, [activeInst, instToDeactivate]);

        // Deactivate instToDeactivate
        var updateInstReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/instructors/{instToDeactivate}")
        {
            Content = JsonContent.Create(new UpdateInstructorRequest(
                UserId: null,
                DisplayOrder: 1,
                IsActive: false,
                Translations: [new InstructorTranslationDto("ar", "أستاذ سيتم تعطيله", "سيرة", "تخصص")]))
        };
        updateInstReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var updateInstRes = await _client.SendAsync(updateInstReq);
        updateInstRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Get course detail
        var detailRes = await _client.GetAsync($"/api/v1/courses/{courseId}");
        detailRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await detailRes.Content.ReadFromJsonAsync<CourseDetailDto>();
        detail.Should().NotBeNull();
        detail!.Instructors.Should().ContainSingle(i => i.InstructorId == activeInst);
        detail.Instructors.Should().NotContain(i => i.InstructorId == instToDeactivate);
    }
}
