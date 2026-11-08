using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Gallery.DTOs;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class GalleryIntegrationTests(CustomWebApplicationFactory factory)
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
    public async Task Upload_AsAdmin_AppearsInPublicList_AndFileRetrievableAnonymously()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.GalleryManage]);

        // 1. Upload gallery image via POST multipart
        using var multipart = new MultipartFormDataContent();
        var imageBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
        var byteContent = new ByteArrayContent(imageBytes);
        byteContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        multipart.Add(byteContent, "file", "event-banner.png");

        var uploadRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery")
        {
            Content = multipart
        };
        uploadRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var uploadResponse = await _client.SendAsync(uploadRequest);
        uploadResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var uploadedItem = await uploadResponse.Content.ReadFromJsonAsync<GalleryDto>();
        uploadedItem.Should().NotBeNull();
        uploadedItem!.Id.Should().NotBeEmpty();
        uploadedItem.FileKey.Should().StartWith("public/gallery/");
        uploadedItem.Url.Should().Be($"/api/v1/files/{uploadedItem.FileKey}");

        // 2. Query public endpoint anonymously
        var publicResponse = await _client.GetAsync("/api/v1/gallery");
        publicResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var publicList = await publicResponse.Content.ReadFromJsonAsync<List<GalleryDto>>();
        publicList.Should().NotBeNull();
        publicList!.Should().Contain(i => i.Id == uploadedItem.Id && i.FileKey == uploadedItem.FileKey);

        // 3. Retrieve physical file anonymously via the file endpoint
        var fileResponse = await _client.GetAsync(uploadedItem.Url);
        fileResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        fileResponse.Content.Headers.ContentType?.MediaType.Should().Be("image/png");
        fileResponse.Headers.CacheControl?.Public.Should().BeTrue();

        var retrievedBytes = await fileResponse.Content.ReadAsByteArrayAsync();
        retrievedBytes.Should().Equal(imageBytes);
    }

    [Fact]
    public async Task Reorder_AsAdmin_ChangesOrderSuccessfully()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.GalleryManage]);

        // Helper to upload an image
        async Task<GalleryDto> UploadImageAsync(string fileName)
        {
            using var form = new MultipartFormDataContent();
            var bytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46 }
                .Concat(Encoding.UTF8.GetBytes($"binary-{fileName}")).ToArray();
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(content, "file", fileName);

            var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery") { Content = form };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var res = await _client.SendAsync(req);
            res.StatusCode.Should().Be(HttpStatusCode.Created);
            return (await res.Content.ReadFromJsonAsync<GalleryDto>())!;
        }

        var item1 = await UploadImageAsync("pic1.jpg");
        var item2 = await UploadImageAsync("pic2.jpg");

        // Fetch current public list to get all existing IDs in order
        var initialList = await (await _client.GetAsync("/api/v1/gallery")).Content.ReadFromJsonAsync<List<GalleryDto>>();
        initialList.Should().NotBeNull();

        // Swap the last two uploaded items
        var reversedIds = initialList!.Select(i => i.Id).ToList();
        var idx1 = reversedIds.IndexOf(item1.Id);
        var idx2 = reversedIds.IndexOf(item2.Id);
        (reversedIds[idx1], reversedIds[idx2]) = (reversedIds[idx2], reversedIds[idx1]);

        // PUT /api/v1/admin/gallery/reorder
        var reorderRequest = new HttpRequestMessage(HttpMethod.Put, "/api/v1/admin/gallery/reorder")
        {
            Content = JsonContent.Create(reversedIds)
        };
        reorderRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var reorderResponse = await _client.SendAsync(reorderRequest);
        reorderResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Verify public list reflects the new order
        var updatedList = await (await _client.GetAsync("/api/v1/gallery")).Content.ReadFromJsonAsync<List<GalleryDto>>();
        updatedList.Should().NotBeNull();

        var newIdx1 = updatedList!.FindIndex(i => i.Id == item1.Id);
        var newIdx2 = updatedList.FindIndex(i => i.Id == item2.Id);
        newIdx2.Should().BeLessThan(newIdx1);
    }

    [Fact]
    public async Task Delete_AsAdmin_RemovesRowAndPhysicalFile()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.GalleryManage]);

        // 1. Upload
        using var form = new MultipartFormDataContent();
        var webpBytes = new byte[] { 0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50, 0x00, 0x00, 0x00, 0x00 };
        var content = new ByteArrayContent(webpBytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/webp");
        form.Add(content, "file", "to-delete.webp");

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var uploadRes = await _client.SendAsync(req);
        var item = await uploadRes.Content.ReadFromJsonAsync<GalleryDto>();

        // Verify file exists
        (await _fileStorage.ExistsAsync(item!.FileKey)).Should().BeTrue();

        // 2. Delete
        var delReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/gallery/{item.Id}");
        delReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var delRes = await _client.SendAsync(delReq);
        delRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 3. Verify removed from public list
        var publicList = await (await _client.GetAsync("/api/v1/gallery")).Content.ReadFromJsonAsync<List<GalleryDto>>();
        publicList.Should().NotContain(i => i.Id == item.Id);

        // 4. Verify physical file is deleted
        (await _fileStorage.ExistsAsync(item.FileKey)).Should().BeFalse();

        // 5. File endpoint returns 404
        var fileRes = await _client.GetAsync(item.Url);
        fileRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Upload_NonImage_RejectedWithBadRequest()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.GalleryManage]);

        using var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes("plain text document"));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(content, "file", "document.txt");

        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task AdminEndpoints_NonAdminUser_ReturnsForbidden()
    {
        var studentToken = GenerateJwt(Roles.Student);

        // POST upload
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([1, 2, 3]), "file", "img.jpg");
        var postReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/gallery") { Content = form };
        postReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var postRes = await _client.SendAsync(postReq);
        postRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // PUT reorder
        var putReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/admin/gallery/reorder")
        {
            Content = JsonContent.Create(new[] { Guid.NewGuid() })
        };
        putReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var putRes = await _client.SendAsync(putReq);
        putRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // DELETE
        var delReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/gallery/{Guid.NewGuid()}");
        delReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var delRes = await _client.SendAsync(delReq);
        delRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdminEndpoints_AnonymousUser_ReturnsUnauthorized()
    {
        // POST upload
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([1, 2, 3]), "file", "img.jpg");
        var postRes = await _client.PostAsync("/api/v1/admin/gallery", form);
        postRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // PUT reorder
        var putRes = await _client.PutAsJsonAsync("/api/v1/admin/gallery/reorder", new[] { Guid.NewGuid() });
        putRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // DELETE
        var delRes = await _client.DeleteAsync($"/api/v1/admin/gallery/{Guid.NewGuid()}");
        delRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
