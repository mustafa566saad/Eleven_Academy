using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Application.Testimonials.DTOs;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class TestimonialsIntegrationTests(CustomWebApplicationFactory factory)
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
    public async Task AdminTestimonials_WithoutAuthentication_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/v1/admin/testimonials");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminTestimonials_StudentUser_ReturnsForbidden()
    {
        var studentToken = GenerateJwt(Roles.Student);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/testimonials");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminTestimonials_ValidationFailure_ReturnsProblemDetails()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.TestimonialsManage]);

        var invalidPayload = new CreateTestimonialRequest(
            AuthorName: "", // invalid empty author
            PhotoStorageKey: null,
            DisplayOrder: 1,
            IsPublished: true,
            Translations:
            [
                new("en", "English only without Arabic", "Engineer")
            ]);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/testimonials")
        {
            Content = JsonContent.Create(invalidPayload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task AdminTestimonials_AdminCrudLifecycle_WorksSuccessfully()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.TestimonialsManage]);
        var uniqueAuthor = $"د. طارق {Guid.NewGuid():N}";

        // 1. CREATE
        var createPayload = new CreateTestimonialRequest(
            AuthorName: uniqueAuthor,
            PhotoStorageKey: "public/gallery/avatar.png",
            DisplayOrder: 10,
            IsPublished: true,
            Translations:
            [
                new("ar", "أفضل تجربة تعليمية مررت بها في البرمجة", "كبير مهندسين"),
                new("en", "The best educational experience in software engineering", "Principal Engineer")
            ]);

        var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/testimonials")
        {
            Content = JsonContent.Create(createPayload)
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createResponse = await _client.SendAsync(createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createResponse.Content.ReadFromJsonAsync<TestimonialDto>();
        created.Should().NotBeNull();
        created!.Id.Should().NotBeEmpty();
        created.AuthorName.Should().Be(uniqueAuthor);
        created.PhotoUrl.Should().Be("/api/v1/files/public/gallery/avatar.png");
        created.Translations.Should().HaveCount(2);

        var id = created.Id;

        // 2. GET BY ID
        var getRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/testimonials/{id}");
        getRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var getResponse = await _client.SendAsync(getRequest);
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var fetched = await getResponse.Content.ReadFromJsonAsync<TestimonialDto>();
        fetched.Should().NotBeNull();
        fetched!.Id.Should().Be(id);
        fetched.AuthorName.Should().Be(uniqueAuthor);

        // 3. UPDATE
        var updatePayload = new UpdateTestimonialRequest(
            AuthorName: uniqueAuthor + " المحدث",
            PhotoStorageKey: null,
            DisplayOrder: 25,
            IsPublished: true,
            Translations:
            [
                new("ar", "محتوى عربي محدث ومطور", "قائد فريق تقني"),
                new("en", "Updated English content", "Tech Lead")
            ]);

        var updateRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/testimonials/{id}")
        {
            Content = JsonContent.Create(updatePayload)
        };
        updateRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var updateResponse = await _client.SendAsync(updateRequest);
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await updateResponse.Content.ReadFromJsonAsync<TestimonialDto>();
        updated.Should().NotBeNull();
        updated!.AuthorName.Should().Be(uniqueAuthor + " المحدث");
        updated.DisplayOrder.Should().Be(25);
        updated.PhotoStorageKey.Should().BeNull();
        updated.PhotoUrl.Should().BeNull();
        updated.Translations.First(t => t.LanguageCode == "ar").Content.Should().Be("محتوى عربي محدث ومطور");

        // 4. DELETE
        var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/testimonials/{id}");
        deleteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var deleteResponse = await _client.SendAsync(deleteRequest);
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 5. VERIFY 404
        var verifyRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/testimonials/{id}");
        verifyRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var verifyResponse = await _client.SendAsync(verifyRequest);
        verifyResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetPublicTestimonials_LanguageSwitching_WorksCorrectly()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.TestimonialsManage]);
        var uniqueAuthor = $"م. نورهان {Guid.NewGuid():N}";

        var createPayload = new CreateTestimonialRequest(
            AuthorName: uniqueAuthor,
            PhotoStorageKey: null,
            DisplayOrder: 1,
            IsPublished: true,
            Translations:
            [
                new("ar", "محتوى التدريب ممتاز للغاية والمدربين محترفين", "مهندسة نظم"),
                new("en", "The training content is outstanding and instructors are very professional", "Systems Engineer")
            ]);

        var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/testimonials")
        {
            Content = JsonContent.Create(createPayload)
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createResponse = await _client.SendAsync(createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResponse.Content.ReadFromJsonAsync<TestimonialDto>();

        // 1. Query public in Arabic
        var arResponse = await _client.GetAsync("/api/v1/testimonials?lang=ar");
        arResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var arList = await arResponse.Content.ReadFromJsonAsync<List<TestimonialDto>>();
        arList.Should().NotBeNull();
        var arItem = arList!.FirstOrDefault(t => t.Id == created!.Id);
        arItem.Should().NotBeNull();
        arItem!.Content.Should().Be("محتوى التدريب ممتاز للغاية والمدربين محترفين");
        arItem.AuthorTitle.Should().Be("مهندسة نظم");

        // 2. Query public in English
        var enResponse = await _client.GetAsync("/api/v1/testimonials?lang=en");
        enResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var enList = await enResponse.Content.ReadFromJsonAsync<List<TestimonialDto>>();
        enList.Should().NotBeNull();
        var enItem = enList!.FirstOrDefault(t => t.Id == created!.Id);
        enItem.Should().NotBeNull();
        enItem!.Content.Should().Be("The training content is outstanding and instructors are very professional");
        enItem.AuthorTitle.Should().Be("Systems Engineer");
    }

    [Fact]
    public async Task GetPublicTestimonials_ArabicFallback_WhenEnglishOmitted()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.TestimonialsManage]);
        var uniqueAuthor = $"سعيد خليل {Guid.NewGuid():N}";

        // Omit English translation completely
        var createPayload = new CreateTestimonialRequest(
            AuthorName: uniqueAuthor,
            PhotoStorageKey: null,
            DisplayOrder: 2,
            IsPublished: true,
            Translations:
            [
                new("ar", "رأي باللغة العربية فقط بدون ترجمة إنجليزية", "طالب متميز")
            ]);

        var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/testimonials")
        {
            Content = JsonContent.Create(createPayload)
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createResponse = await _client.SendAsync(createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResponse.Content.ReadFromJsonAsync<TestimonialDto>();

        // Requesting ?lang=en falls back to Arabic content
        var enResponse = await _client.GetAsync("/api/v1/testimonials?lang=en");
        enResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var enList = await enResponse.Content.ReadFromJsonAsync<List<TestimonialDto>>();
        enList.Should().NotBeNull();
        var enItem = enList!.FirstOrDefault(t => t.Id == created!.Id);
        enItem.Should().NotBeNull();
        enItem!.Content.Should().Be("رأي باللغة العربية فقط بدون ترجمة إنجليزية");
        enItem.AuthorTitle.Should().Be("طالب متميز");
    }

    [Fact]
    public async Task GetPublicTestimonials_UnpublishedHiddenFromPublic_VisibleToAdmin()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.TestimonialsManage]);
        var publishedAuthor = $"منشور {Guid.NewGuid():N}";
        var unpublishedAuthor = $"مسودة {Guid.NewGuid():N}";

        // Published
        var pubRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/testimonials")
        {
            Content = JsonContent.Create(new CreateTestimonialRequest(
                AuthorName: publishedAuthor,
                PhotoStorageKey: null,
                DisplayOrder: 5,
                IsPublished: true,
                Translations: [new("ar", "محتوى منشور", null)]))
        };
        pubRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var pubResponse = await _client.SendAsync(pubRequest);
        pubResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var publishedItem = await pubResponse.Content.ReadFromJsonAsync<TestimonialDto>();

        // Unpublished
        var unpubRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/testimonials")
        {
            Content = JsonContent.Create(new CreateTestimonialRequest(
                AuthorName: unpublishedAuthor,
                PhotoStorageKey: null,
                DisplayOrder: 6,
                IsPublished: false,
                Translations: [new("ar", "محتوى غير منشور", null)]))
        };
        unpubRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var unpubResponse = await _client.SendAsync(unpubRequest);
        unpubResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var unpublishedItem = await unpubResponse.Content.ReadFromJsonAsync<TestimonialDto>();

        // Public endpoint
        var publicResponse = await _client.GetAsync("/api/v1/testimonials");
        publicResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var publicList = await publicResponse.Content.ReadFromJsonAsync<List<TestimonialDto>>();
        publicList.Should().NotBeNull();
        publicList!.Should().Contain(t => t.Id == publishedItem!.Id);
        publicList.Should().NotContain(t => t.Id == unpublishedItem!.Id);

        // Admin endpoint
        var adminListRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/testimonials");
        adminListRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var adminListResponse = await _client.SendAsync(adminListRequest);
        adminListResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var adminList = await adminListResponse.Content.ReadFromJsonAsync<List<TestimonialDto>>();
        adminList.Should().NotBeNull();
        adminList!.Should().Contain(t => t.Id == publishedItem!.Id);
        adminList.Should().Contain(t => t.Id == unpublishedItem!.Id);
    }
}
