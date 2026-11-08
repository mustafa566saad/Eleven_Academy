using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class FilesEndpointIntegrationTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IFileStorage _fileStorage = factory.Services.CreateScope().ServiceProvider.GetRequiredService<IFileStorage>();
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
    public async Task GetFile_AnonymousUser_WithPublicFile_ReturnsOkAndStreamsFile()
    {
        // 1. Upload public file directly via IFileStorage with valid JPEG magic bytes
        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };
        using var stream = new MemoryStream(jpegBytes);
        var key = await _fileStorage.SaveAsync(stream, "banner.jpg", "image/jpeg", "public/banners");

        // 2. Anonymous request
        var response = await _client.GetAsync($"/api/v1/files/{key}");

        // 3. Assertions
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("image/jpeg");
        response.Headers.CacheControl?.Public.Should().BeTrue();
        response.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");

        var body = await response.Content.ReadAsByteArrayAsync();
        body.Should().Equal(jpegBytes);
    }

    [Fact]
    public async Task GetFile_AnonymousUser_WithPrivateFile_ReturnsUnauthorized()
    {
        // 1. Upload private file directly via IFileStorage
        const string fileContent = "Secret invoice content";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(fileContent));
        var key = await _fileStorage.SaveAsync(stream, "invoice.pdf", "application/pdf", "invoices");

        // 2. Anonymous request
        var response = await _client.GetAsync($"/api/v1/files/{key}");

        // 3. Assertions
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.CacheControl?.NoStore.Should().BeTrue();
    }

    [Fact]
    public async Task GetFile_StudentUser_WithPrivateFile_ReturnsForbidden()
    {
        // 1. Upload private file
        const string fileContent = "Admin confidential reports";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(fileContent));
        var key = await _fileStorage.SaveAsync(stream, "report.pdf", "application/pdf", "reports");

        // 2. Student request (authenticated, but no files.read.any permission)
        var studentToken = GenerateJwt(Roles.Student);
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/files/{key}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        var response = await _client.SendAsync(request);

        // 3. Assertions
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        response.Headers.CacheControl?.NoStore.Should().BeTrue();
    }

    [Fact]
    public async Task GetFile_AdminWithFilesReadAny_ReturnsOkAndStreamsFile()
    {
        // 1. Upload private file
        const string fileContent = "Teacher private notes";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(fileContent));
        var key = await _fileStorage.SaveAsync(stream, "notes.pdf", "application/pdf", "private_notes");

        // 2. Admin request with files.read.any permission
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.FilesReadAny]);
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/files/{key}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);

        // 3. Assertions
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/pdf");
        response.Headers.CacheControl?.NoStore.Should().BeTrue();
        response.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
        response.Content.Headers.ContentDisposition?.DispositionType.Should().Be("attachment");
        response.Content.Headers.ContentDisposition?.FileName.Should().Be(Path.GetFileName(key));

        var body = await response.Content.ReadAsStringAsync();
        body.Should().Be(fileContent);
    }

    [Fact]
    public async Task GetFile_NonExistentFile_ReturnsNotFound()
    {
        var response = await _client.GetAsync("/api/v1/files/public/nonexistent_missing_file.jpg");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("public%2F..%2F..%2Fappsettings.json")]
    [InlineData("public%2F..%2Fsecrets.txt")]
    [InlineData("public%5Cnested%5Cimage.png")]
    [InlineData("C:%2FWindows%2Fsystem32")]
    public async Task GetFile_PathTraversalAttempt_ReturnsBadRequest(string maliciousKey)
    {
        var response = await _client.GetAsync($"/api/v1/files/{maliciousKey}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
