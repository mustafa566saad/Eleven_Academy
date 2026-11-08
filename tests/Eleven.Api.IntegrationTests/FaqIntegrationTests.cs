using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Application.Faq.DTOs;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class FaqIntegrationTests(CustomWebApplicationFactory factory)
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
    public async Task AdminFaq_WithoutAuthentication_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/v1/admin/faq");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminFaq_StudentUser_ReturnsForbidden()
    {
        var studentToken = GenerateJwt(Roles.Student);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/faq");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminFaq_ValidationFailure_ReturnsProblemDetails()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.FaqManage]);

        var invalidPayload = new CreateFaqItemRequest(
            DisplayOrder: 1,
            IsPublished: true,
            Translations:
            [
                new("en", "English question only", "English answer only")
            ]);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/faq")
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
    public async Task AdminFaq_AdminCrudLifecycle_WorksSuccessfully()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.FaqManage]);
        var uniqueQuestion = $"ما هي الدبلومات المتاحة؟ {Guid.NewGuid():N}";

        // 1. CREATE
        var createPayload = new CreateFaqItemRequest(
            DisplayOrder: 10,
            IsPublished: true,
            Translations:
            [
                new("ar", uniqueQuestion, "دبلومة هندسة البرمجيات ودبلومة الذكاء الاصطناعي."),
                new("en", "What diplomas are available?", "Software Engineering and Artificial Intelligence diplomas.")
            ]);

        var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/faq")
        {
            Content = JsonContent.Create(createPayload)
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createResponse = await _client.SendAsync(createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createResponse.Content.ReadFromJsonAsync<FaqItemDto>();
        created.Should().NotBeNull();
        created!.Id.Should().NotBeEmpty();
        created.DisplayOrder.Should().Be(10);
        created.Translations.Should().HaveCount(2);

        var id = created.Id;

        // 2. GET BY ID
        var getRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/faq/{id}");
        getRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var getResponse = await _client.SendAsync(getRequest);
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var fetched = await getResponse.Content.ReadFromJsonAsync<FaqItemDto>();
        fetched.Should().NotBeNull();
        fetched!.Id.Should().Be(id);
        fetched.Question.Should().Be(uniqueQuestion);

        // 3. UPDATE
        var updatePayload = new UpdateFaqItemRequest(
            DisplayOrder: 20,
            IsPublished: true,
            Translations:
            [
                new("ar", uniqueQuestion + " (محدث)", "دبلومات حديثة ومطورة."),
                new("en", "Updated question?", "Updated answer.")
            ]);

        var updateRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/faq/{id}")
        {
            Content = JsonContent.Create(updatePayload)
        };
        updateRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var updateResponse = await _client.SendAsync(updateRequest);
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await updateResponse.Content.ReadFromJsonAsync<FaqItemDto>();
        updated.Should().NotBeNull();
        updated!.DisplayOrder.Should().Be(20);
        updated.Translations.First(t => t.LanguageCode == "ar").Question.Should().Be(uniqueQuestion + " (محدث)");

        // 4. DELETE
        var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/faq/{id}");
        deleteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var deleteResponse = await _client.SendAsync(deleteRequest);
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 5. VERIFY 404
        var verifyRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/faq/{id}");
        verifyRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var verifyResponse = await _client.SendAsync(verifyRequest);
        verifyResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetPublicFaq_WithArabicLanguage_ReturnsArabicContent()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.FaqManage]);
        var uniqueQuestion = $"هل الحضور إجباري؟ {Guid.NewGuid():N}";

        var createPayload = new CreateFaqItemRequest(
            DisplayOrder: 1,
            IsPublished: true,
            Translations:
            [
                new("ar", uniqueQuestion, "نعم، الحضور إلزامي بنسبة 80% على الأقل."),
                new("en", "Is attendance mandatory?", "Yes, at least 80% attendance is required.")
            ]);

        var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/faq")
        {
            Content = JsonContent.Create(createPayload)
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createResponse = await _client.SendAsync(createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResponse.Content.ReadFromJsonAsync<FaqItemDto>();

        // Query public in Arabic
        var arResponse = await _client.GetAsync("/api/v1/faq?lang=ar");
        arResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var arList = await arResponse.Content.ReadFromJsonAsync<List<FaqItemDto>>();
        arList.Should().NotBeNull();
        var arItem = arList!.FirstOrDefault(f => f.Id == created!.Id);
        arItem.Should().NotBeNull();
        arItem!.Question.Should().Be(uniqueQuestion);
        arItem.Answer.Should().Be("نعم، الحضور إلزامي بنسبة 80% على الأقل.");
    }

    [Fact]
    public async Task GetPublicFaq_WithEnglishLanguage_ReturnsEnglishContent()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.FaqManage]);
        var uniqueQuestion = $"هل توجد اختبارات قبول؟ {Guid.NewGuid():N}";

        var createPayload = new CreateFaqItemRequest(
            DisplayOrder: 2,
            IsPublished: true,
            Translations:
            [
                new("ar", uniqueQuestion, "نعم، اختبار قبول في أساسيات البرمجة والمنطق."),
                new("en", "Are there admission tests?", "Yes, an exam covering basic programming and logic.")
            ]);

        var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/faq")
        {
            Content = JsonContent.Create(createPayload)
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createResponse = await _client.SendAsync(createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResponse.Content.ReadFromJsonAsync<FaqItemDto>();

        // Query public in English
        var enResponse = await _client.GetAsync("/api/v1/faq?lang=en");
        enResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var enList = await enResponse.Content.ReadFromJsonAsync<List<FaqItemDto>>();
        enList.Should().NotBeNull();
        var enItem = enList!.FirstOrDefault(f => f.Id == created!.Id);
        enItem.Should().NotBeNull();
        enItem!.Question.Should().Be("Are there admission tests?");
        enItem.Answer.Should().Be("Yes, an exam covering basic programming and logic.");
    }

    [Fact]
    public async Task GetPublicFaq_ArabicFallback_WhenEnglishOmitted()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.FaqManage]);
        var uniqueQuestion = $"سؤال عربي فقط؟ {Guid.NewGuid():N}";

        var createPayload = new CreateFaqItemRequest(
            DisplayOrder: 3,
            IsPublished: true,
            Translations:
            [
                new("ar", uniqueQuestion, "إجابة عربية فقط بدون ترجمة إنجليزية.")
            ]);

        var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/faq")
        {
            Content = JsonContent.Create(createPayload)
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createResponse = await _client.SendAsync(createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResponse.Content.ReadFromJsonAsync<FaqItemDto>();

        // Query public with ?lang=en, falls back to Arabic
        var enResponse = await _client.GetAsync("/api/v1/faq?lang=en");
        enResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var enList = await enResponse.Content.ReadFromJsonAsync<List<FaqItemDto>>();
        enList.Should().NotBeNull();
        var enItem = enList!.FirstOrDefault(f => f.Id == created!.Id);
        enItem.Should().NotBeNull();
        enItem!.Question.Should().Be(uniqueQuestion);
        enItem.Answer.Should().Be("إجابة عربية فقط بدون ترجمة إنجليزية.");
    }

    [Fact]
    public async Task GetPublicFaq_UnpublishedHiddenFromPublic_VisibleToAdmin()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.FaqManage]);
        var pubQuestion = $"سؤال منشور؟ {Guid.NewGuid():N}";
        var unpubQuestion = $"سؤال مسودة؟ {Guid.NewGuid():N}";

        // 1. Published item
        var pubRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/faq")
        {
            Content = JsonContent.Create(new CreateFaqItemRequest(
                DisplayOrder: 1,
                IsPublished: true,
                Translations: [new("ar", pubQuestion, "إجابة منشورة")]))
        };
        pubRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var pubResponse = await _client.SendAsync(pubRequest);
        pubResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var publishedItem = await pubResponse.Content.ReadFromJsonAsync<FaqItemDto>();

        // 2. Unpublished item
        var unpubRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/faq")
        {
            Content = JsonContent.Create(new CreateFaqItemRequest(
                DisplayOrder: 2,
                IsPublished: false,
                Translations: [new("ar", unpubQuestion, "إجابة مسودة")]))
        };
        unpubRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var unpubResponse = await _client.SendAsync(unpubRequest);
        unpubResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var unpublishedItem = await unpubResponse.Content.ReadFromJsonAsync<FaqItemDto>();

        // 3. Public GET
        var publicResponse = await _client.GetAsync("/api/v1/faq");
        publicResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var publicList = await publicResponse.Content.ReadFromJsonAsync<List<FaqItemDto>>();
        publicList.Should().NotBeNull();
        publicList!.Should().Contain(f => f.Id == publishedItem!.Id);
        publicList.Should().NotContain(f => f.Id == unpublishedItem!.Id);

        // 4. Admin GET
        var adminRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/faq");
        adminRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var adminResponse = await _client.SendAsync(adminRequest);
        adminResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var adminList = await adminResponse.Content.ReadFromJsonAsync<List<FaqItemDto>>();
        adminList.Should().NotBeNull();
        adminList!.Should().Contain(f => f.Id == publishedItem!.Id);
        adminList.Should().Contain(f => f.Id == unpublishedItem!.Id);
    }
}
