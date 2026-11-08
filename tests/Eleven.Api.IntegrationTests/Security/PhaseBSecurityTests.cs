using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Storage;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Security;

public class PhaseBSecurityTests(CustomWebApplicationFactory factory)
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
    public async Task S14_UploadSvg_ReturnsBadRequest400()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.GalleryManage]);

        using var form = new MultipartFormDataContent();
        var svgContent = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><circle r=\"10\"/></svg>");
        var content = new ByteArrayContent(svgContent);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/svg+xml");
        form.Add(content, "file", "malicious.svg");

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task S16_UploadJpgWithNonImageBytes_ReturnsBadRequest400()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.GalleryManage]);

        using var form = new MultipartFormDataContent();
        // Plain text bytes inside a .jpg file
        var nonImageBytes = Encoding.UTF8.GetBytes("This is not a real JPEG image file at all");
        var content = new ByteArrayContent(nonImageBytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(content, "file", "fake_image.jpg");

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task S18_UploadOversizeFile_ReturnsPayloadTooLarge413()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.GalleryManage]);

        using var form = new MultipartFormDataContent();
        // FileStorageOptions.DefaultMaxFileSizeBytes is 10 MB. Send 10 MB + 1024 bytes.
        var oversizeStream = new FakeOversizedStream(FileStorageOptions.DefaultMaxFileSizeBytes + 1024);
        var content = new StreamContent(oversizeStream);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(content, "file", "huge.jpg");

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge); // 413
    }

    [Fact]
    public async Task S15_S17_HeadersPresent_PublicImage_HasNosniffAndInlineContentDisposition()
    {
        // 1. Save a valid JPEG under public/
        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };
        using var stream = new MemoryStream(jpegBytes);
        var key = await _fileStorage.SaveAsync(stream, "photo.jpg", "image/jpeg", "public/gallery");

        // 2. GET file
        var response = await _client.GetAsync($"/api/v1/files/{key}");

        // 3. Verify S15 (nosniff) & S17 (inline disposition for public image)
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
        response.Content.Headers.ContentDisposition.Should().NotBeNull();
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("inline");
        response.Content.Headers.ContentDisposition!.FileName.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task S17_PrivateFile_HasAttachmentContentDispositionWithSanitizedFileName()
    {
        // 1. Save a private PDF
        var pdfBytes = Encoding.UTF8.GetBytes("%PDF-1.4\n1 0 obj\n<<>>\nendobj");
        using var stream = new MemoryStream(pdfBytes);
        var key = await _fileStorage.SaveAsync(stream, "document\"malicious\r\n.pdf", "application/pdf", "private_docs");

        // 2. Request as Admin with files.read.any
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.FilesReadAny]);
        var req = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/files/{key}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(req);

        // 3. Verify S17 attachment disposition
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentDisposition.Should().NotBeNull();
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        response.Content.Headers.ContentDisposition!.FileName.Should().NotContain("\"\"");
        response.Content.Headers.ContentDisposition!.FileName.Should().NotContain("\r");
        response.Content.Headers.ContentDisposition!.FileName.Should().NotContain("\n");
    }

    [Fact]
    public async Task S19_UppercasePublicKey_IsNotTreatedAsPublic_ReturnsUnauthorizedWhenAnonymous()
    {
        // A key starting with "PUBLIC/" should NOT be treated as public
        var response = await _client.GetAsync("/api/v1/files/PUBLIC/gallery/some_file.jpg");

        // Must require authentication (401), not 404 or 200
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private sealed class FakeOversizedStream(long length) : Stream
    {
        private long _position;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _position; set => _position = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = length - _position;
            if (remaining <= 0) return 0;
            var toRead = (int)Math.Min(count, remaining);
            // Write JPEG magic header at the very beginning
            if (_position == 0 && toRead >= 4)
            {
                buffer[offset] = 0xFF;
                buffer[offset + 1] = 0xD8;
                buffer[offset + 2] = 0xFF;
                buffer[offset + 3] = 0xE0;
                for (var i = 4; i < toRead; i++) buffer[offset + i] = 0;
            }
            else
            {
                Array.Clear(buffer, offset, toRead);
            }
            _position += toRead;
            return toRead;
        }
        public override long Seek(long offset, SeekOrigin origin) =>
            _position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => length + offset,
                _ => _position
            };
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }
}
