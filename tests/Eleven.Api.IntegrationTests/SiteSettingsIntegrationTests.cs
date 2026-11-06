using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eleven.Application.SiteSettings.DTOs;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class SiteSettingsIntegrationTests(CustomWebApplicationFactory factory)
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
    public async Task GetPublicSettings_DefaultLanguage_ReturnsArabicSeededValues()
    {
        var response = await _client.GetAsync("/api/v1/site-settings");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var map = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>();

        map.Should().NotBeNull();
        map!.Should().ContainKey("academy.name");
        map["academy.name"].Should().Be("أكاديمية إليفن");
        map.Should().ContainKey("contact.phone");
        map["contact.phone"].Should().Be("+201000000000");
    }

    [Fact]
    public async Task GetPublicSettings_WithEnglishQueryParam_ReturnsEnglishValues()
    {
        var response = await _client.GetAsync("/api/v1/site-settings?lang=en");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var map = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>();

        map.Should().NotBeNull();
        map!.Should().ContainKey("academy.name");
        map["academy.name"].Should().Be("Eleven Academy");
        map.Should().ContainKey("about.text");
        map["about.text"].Should().Be("A premier software engineering and artificial intelligence academy empowering developers with world-class skills.");
    }

    [Fact]
    public async Task GetPublicSettings_WithAcceptLanguageHeader_ReturnsEnglishValues()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/site-settings");
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en-US"));

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var map = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>();

        map.Should().NotBeNull();
        map!.Should().ContainKey("academy.name");
        map["academy.name"].Should().Be("Eleven Academy");
    }

    [Fact]
    public async Task AdminSiteSettings_WithoutAuthentication_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/v1/admin/site-settings");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AdminSiteSettings_StudentUser_ReturnsForbidden()
    {
        var studentToken = GenerateJwt(Roles.Student);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/site-settings");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminSiteSettings_ValidationFailure_ReturnsProblemDetails()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.SiteSettingsManage]);

        // Missing Arabic translation
        var invalidPayload = new
        {
            Key = "test.invalid.setting",
            ValueType = "Text",
            IsPublic = true,
            Description = "Invalid setting without Arabic",
            Translations = new[]
            {
                new { LanguageCode = "en", Value = "Only English" }
            }
        };

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/site-settings")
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
    public async Task AdminSiteSettings_AdminCrudLifecycle_WorksSuccessfully()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.SiteSettingsManage]);
        var key = $"test.tagline.{Guid.NewGuid():N}";

        // 1. CREATE
        var createPayload = new
        {
            Key = key,
            ValueType = "Text",
            Value = (string?)null,
            IsPublic = true,
            Description = "Test tagline setting",
            Translations = new[]
            {
                new { LanguageCode = "ar", Value = "شعار تجريبي جديد" },
                new { LanguageCode = "en", Value = "Brand new test tagline" }
            }
        };

        var createRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/site-settings")
        {
            Content = JsonContent.Create(createPayload)
        };
        createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var createResponse = await _client.SendAsync(createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var createdDto = await createResponse.Content.ReadFromJsonAsync<SiteSettingDto>();
        createdDto.Should().NotBeNull();
        createdDto!.Key.Should().Be(key);
        createdDto.Translations.Should().HaveCount(2);

        // 2. GET BY KEY
        var getRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/site-settings/{key}");
        getRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var getResponse = await _client.SendAsync(getRequest);
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var fetchedDto = await getResponse.Content.ReadFromJsonAsync<SiteSettingDto>();
        fetchedDto.Should().NotBeNull();
        fetchedDto!.Key.Should().Be(key);
        fetchedDto.Translations.First(t => t.LanguageCode == "ar").Value.Should().Be("شعار تجريبي جديد");

        // 3. UPDATE
        var updatePayload = new
        {
            ValueType = "Text",
            Value = (string?)null,
            IsPublic = true,
            Description = "Updated description",
            Translations = new[]
            {
                new { LanguageCode = "ar", Value = "شعار تجريبي محدث" },
                new { LanguageCode = "en", Value = "Updated test tagline" }
            }
        };

        var updateRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/site-settings/{key}")
        {
            Content = JsonContent.Create(updatePayload)
        };
        updateRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var updateResponse = await _client.SendAsync(updateRequest);
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var updatedDto = await updateResponse.Content.ReadFromJsonAsync<SiteSettingDto>();
        updatedDto.Should().NotBeNull();
        updatedDto!.Translations.First(t => t.LanguageCode == "ar").Value.Should().Be("شعار تجريبي محدث");
        updatedDto.Translations.First(t => t.LanguageCode == "en").Value.Should().Be("Updated test tagline");

        // 4. DELETE
        var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/site-settings/{key}");
        deleteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var deleteResponse = await _client.SendAsync(deleteRequest);
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 5. VERIFY 404 AFTER DELETE
        var verifyRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/site-settings/{key}");
        verifyRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var verifyResponse = await _client.SendAsync(verifyRequest);
        verifyResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
