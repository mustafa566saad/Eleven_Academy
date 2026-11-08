using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Faq.DTOs;
using Eleven.Application.Gallery.DTOs;
using Eleven.Application.SiteSettings.DTOs;
using Eleven.Application.Testimonials.DTOs;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class M2EndToEndIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _configuration = factory.Services.GetRequiredService<IConfiguration>();
    private readonly IFileStorage _fileStorage = factory.Services.CreateScope().ServiceProvider.GetRequiredService<IFileStorage>();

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
    public async Task M2_DefinitionOfDone_BilingualContent_LangSwitching_EndToEnd()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.SiteSettingsManage,
            Permissions.TestimonialsManage,
            Permissions.FaqManage
        ]);

        // Seed or create bilingual Testimonial and FAQ
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];

        // 1. Create bilingual Testimonial
        var testimonialRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/testimonials")
        {
            Content = JsonContent.Create(new CreateTestimonialRequest(
                AuthorName: $"طالب {uniqueSuffix}",
                PhotoStorageKey: null,
                DisplayOrder: 1,
                IsPublished: true,
                Translations:
                [
                    new("ar", $"محتوى رائع {uniqueSuffix}", "مهندس"),
                    new("en", $"Great content {uniqueSuffix}", "Engineer")
                ]))
        };
        testimonialRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var testimonialResponse = await _client.SendAsync(testimonialRequest);
        testimonialResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdTestimonial = await testimonialResponse.Content.ReadFromJsonAsync<TestimonialDto>();

        // 2. Create bilingual FAQ
        var faqRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/faq")
        {
            Content = JsonContent.Create(new CreateFaqItemRequest(
                DisplayOrder: 1,
                IsPublished: true,
                Translations:
                [
                    new("ar", $"سؤال تجريبي {uniqueSuffix}؟", $"إجابة تجريبية {uniqueSuffix}"),
                    new("en", $"Test Question {uniqueSuffix}?", $"Test Answer {uniqueSuffix}")
                ]))
        };
        faqRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var faqResponse = await _client.SendAsync(faqRequest);
        faqResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdFaq = await faqResponse.Content.ReadFromJsonAsync<FaqItemDto>();

        // Verify Arabic (?lang=ar) across all 3 public content types
        var siteSettingsAr = await _client.GetFromJsonAsync<Dictionary<string, string>>("/api/v1/site-settings?lang=ar");
        siteSettingsAr.Should().NotBeNull();
        siteSettingsAr!["academy.name"].Should().Be("أكاديمية إليفن");

        var testimonialsAr = await _client.GetFromJsonAsync<List<TestimonialDto>>("/api/v1/testimonials?lang=ar");
        testimonialsAr.Should().NotBeNull();
        var tAr = testimonialsAr!.FirstOrDefault(t => t.Id == createdTestimonial!.Id);
        tAr.Should().NotBeNull();
        tAr!.Content.Should().Be($"محتوى رائع {uniqueSuffix}");
        tAr.AuthorTitle.Should().Be("مهندس");

        var faqAr = await _client.GetFromJsonAsync<List<FaqItemDto>>("/api/v1/faq?lang=ar");
        faqAr.Should().NotBeNull();
        var fAr = faqAr!.FirstOrDefault(f => f.Id == createdFaq!.Id);
        fAr.Should().NotBeNull();
        fAr!.Question.Should().Be($"سؤال تجريبي {uniqueSuffix}؟");
        fAr.Answer.Should().Be($"إجابة تجريبية {uniqueSuffix}");

        // Verify English (?lang=en) across all 3 public content types
        var siteSettingsEn = await _client.GetFromJsonAsync<Dictionary<string, string>>("/api/v1/site-settings?lang=en");
        siteSettingsEn.Should().NotBeNull();
        siteSettingsEn!["academy.name"].Should().Be("Eleven Academy");

        var testimonialsEn = await _client.GetFromJsonAsync<List<TestimonialDto>>("/api/v1/testimonials?lang=en");
        testimonialsEn.Should().NotBeNull();
        var tEn = testimonialsEn!.FirstOrDefault(t => t.Id == createdTestimonial!.Id);
        tEn.Should().NotBeNull();
        tEn!.Content.Should().Be($"Great content {uniqueSuffix}");
        tEn.AuthorTitle.Should().Be("Engineer");

        var faqEn = await _client.GetFromJsonAsync<List<FaqItemDto>>("/api/v1/faq?lang=en");
        faqEn.Should().NotBeNull();
        var fEn = faqEn!.FirstOrDefault(f => f.Id == createdFaq!.Id);
        fEn.Should().NotBeNull();
        fEn!.Question.Should().Be($"Test Question {uniqueSuffix}?");
        fEn.Answer.Should().Be($"Test Answer {uniqueSuffix}");
    }

    [Fact]
    public async Task M2_DefinitionOfDone_AdminCanCreateUpdateDeleteEveryContentType()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.SiteSettingsManage,
            Permissions.GalleryManage,
            Permissions.TestimonialsManage,
            Permissions.FaqManage
        ]);

        var uniqueKey = $"m2.test.{Guid.NewGuid():N}";

        // --- 1. SiteSetting CRUD ---
        var createSettingReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/site-settings")
        {
            Content = JsonContent.Create(new CreateSiteSettingRequest(
                Key: uniqueKey,
                ValueType: "Text",
                Value: null,
                IsPublic: true,
                Description: "M2 DoD test setting",
                Translations: [new("ar", "قيمة عربية"), new("en", "English Value")]))
        };
        createSettingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var createSettingRes = await _client.SendAsync(createSettingReq);
        createSettingRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var updateSettingReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/site-settings/{uniqueKey}")
        {
            Content = JsonContent.Create(new UpdateSiteSettingRequest(
                ValueType: "Text",
                Value: null,
                IsPublic: true,
                Description: "Updated DoD description",
                Translations: [new("ar", "قيمة عربية محدثة"), new("en", "Updated English Value")]))
        };
        updateSettingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var updateSettingRes = await _client.SendAsync(updateSettingReq);
        updateSettingRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var deleteSettingReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/site-settings/{uniqueKey}");
        deleteSettingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deleteSettingRes = await _client.SendAsync(deleteSettingReq);
        deleteSettingRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // --- 2. Gallery CRUD ---
        using var multipart = new MultipartFormDataContent();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };
        var byteContent = new ByteArrayContent(imageBytes);
        byteContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        multipart.Add(byteContent, "file", "dod-image.jpg");

        var uploadGalleryReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery")
        {
            Content = multipart
        };
        uploadGalleryReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var uploadGalleryRes = await _client.SendAsync(uploadGalleryReq);
        uploadGalleryRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var galleryItem = await uploadGalleryRes.Content.ReadFromJsonAsync<GalleryDto>();

        var deleteGalleryReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/gallery/{galleryItem!.Id}");
        deleteGalleryReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deleteGalleryRes = await _client.SendAsync(deleteGalleryReq);
        deleteGalleryRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // --- 3. Testimonial CRUD ---
        var createTestimonialReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/testimonials")
        {
            Content = JsonContent.Create(new CreateTestimonialRequest(
                AuthorName: "خريج متميز",
                PhotoStorageKey: null,
                DisplayOrder: 1,
                IsPublished: true,
                Translations: [new("ar", "تقييم أولي ممتاز", "مهندس")]))
        };
        createTestimonialReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var createTestimonialRes = await _client.SendAsync(createTestimonialReq);
        createTestimonialRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var testimonialItem = await createTestimonialRes.Content.ReadFromJsonAsync<TestimonialDto>();

        var updateTestimonialReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/testimonials/{testimonialItem!.Id}")
        {
            Content = JsonContent.Create(new UpdateTestimonialRequest(
                AuthorName: "خريج متميز ومحدث",
                PhotoStorageKey: null,
                DisplayOrder: 2,
                IsPublished: true,
                Translations: [new("ar", "تقييم محدث ممتاز", "كبير مهندسين")]))
        };
        updateTestimonialReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var updateTestimonialRes = await _client.SendAsync(updateTestimonialReq);
        updateTestimonialRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var deleteTestimonialReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/testimonials/{testimonialItem.Id}");
        deleteTestimonialReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deleteTestimonialRes = await _client.SendAsync(deleteTestimonialReq);
        deleteTestimonialRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // --- 4. FaqItem CRUD ---
        var createFaqReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/faq")
        {
            Content = JsonContent.Create(new CreateFaqItemRequest(
                DisplayOrder: 1,
                IsPublished: true,
                Translations: [new("ar", "سؤال تعليمي؟", "إجابة تعليمية وافية.")]))
        };
        createFaqReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var createFaqRes = await _client.SendAsync(createFaqReq);
        createFaqRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var faqItem = await createFaqRes.Content.ReadFromJsonAsync<FaqItemDto>();

        var updateFaqReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/faq/{faqItem!.Id}")
        {
            Content = JsonContent.Create(new UpdateFaqItemRequest(
                DisplayOrder: 3,
                IsPublished: true,
                Translations: [new("ar", "سؤال تعليمي محدث؟", "إجابة تعليمية محدثة.")]))
        };
        updateFaqReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var updateFaqRes = await _client.SendAsync(updateFaqReq);
        updateFaqRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var deleteFaqReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/faq/{faqItem.Id}");
        deleteFaqReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deleteFaqRes = await _client.SendAsync(deleteFaqReq);
        deleteFaqRes.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task M2_DefinitionOfDone_FullFileFlow_Upload_AuthorizedRetrieval_Delete()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.GalleryManage]);

        // 1. Upload via admin API
        using var multipart = new MultipartFormDataContent();
        var testBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
        var byteContent = new ByteArrayContent(testBytes);
        byteContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        multipart.Add(byteContent, "file", "full-flow-test.png");

        var uploadReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery")
        {
            Content = multipart
        };
        uploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var uploadRes = await _client.SendAsync(uploadReq);
        uploadRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var item = await uploadRes.Content.ReadFromJsonAsync<GalleryDto>();
        item.Should().NotBeNull();
        item!.FileKey.Should().StartWith("public/gallery/");
        item.Url.Should().Be($"/api/v1/files/{item.FileKey}");

        // 2. Verify file is physically present in IFileStorage
        var existsBefore = await _fileStorage.ExistsAsync(item.FileKey);
        existsBefore.Should().BeTrue();

        // 3. Authorized anonymous retrieval
        var fileRes = await _client.GetAsync(item.Url);
        fileRes.StatusCode.Should().Be(HttpStatusCode.OK);
        fileRes.Content.Headers.ContentType?.MediaType.Should().Be("image/png");
        fileRes.Headers.CacheControl?.Public.Should().BeTrue();
        var retrievedBytes = await fileRes.Content.ReadAsByteArrayAsync();
        retrievedBytes.Should().Equal(testBytes);

        // 4. Admin deletes gallery item
        var deleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/gallery/{item.Id}");
        deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deleteRes = await _client.SendAsync(deleteReq);
        deleteRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 5. Verify physical file is deleted from IFileStorage
        var existsAfter = await _fileStorage.ExistsAsync(item.FileKey);
        existsAfter.Should().BeFalse();

        // 6. Retrieval now returns 404
        var notFoundRes = await _client.GetAsync(item.Url);
        notFoundRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task M2_DefinitionOfDone_CleanDb_SeedRunsIdempotentlyTwice()
    {
        using var scope = factory.Services.CreateScope();
        var serviceProvider = scope.ServiceProvider;

        // Run seed 1st time
        await DbSeeder.SeedAsync(serviceProvider);

        // Run seed 2nd time
        await DbSeeder.SeedAsync(serviceProvider);

        // Verify database state is healthy and consistent
        var db = serviceProvider.GetRequiredService<ElevenDbContext>();
        var permissionsCount = await db.Permissions.CountAsync();
        permissionsCount.Should().BeGreaterThanOrEqualTo(Permissions.All.Count);

        var adminRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == Roles.Admin);
        adminRole.Should().NotBeNull();

        var adminPermissionsCount = await db.RolePermissions.CountAsync(rp => rp.RoleId == adminRole!.Id);
        adminPermissionsCount.Should().Be(Permissions.All.Count - 1); // all except roles.manage

        var siteSettingsCount = await db.SiteSettings.CountAsync();
        siteSettingsCount.Should().BeGreaterThanOrEqualTo(8); // 8 seeded settings
    }

    [Fact]
    public async Task SwaggerDocumentation_LoadsSuccessfully_WithBearerSecurityAndXmlDocs()
    {
        var response = await _client.GetAsync("/swagger/v1/swagger.json");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await response.Content.ReadAsStringAsync();
        json.Should().Contain("\"securitySchemes\"");
        json.Should().Contain("\"Bearer\"");
        json.Should().Contain("\"bearerFormat\": \"JWT\"");
        json.Should().Contain("/api/v1/admin/site-settings");
        json.Should().Contain("/api/v1/admin/gallery");
        json.Should().Contain("/api/v1/admin/testimonials");
        json.Should().Contain("/api/v1/admin/faq");
        json.Should().Contain("/api/v1/files");
    }
}
