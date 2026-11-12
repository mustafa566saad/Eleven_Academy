using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Recordings.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Recordings;

public class AdminRecordingsIntegrationTests(CustomWebApplicationFactory factory)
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
            expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private void SetAuthHeader(string? token)
    {
        _client.DefaultRequestHeaders.Authorization = token is not null
            ? new AuthenticationHeaderValue("Bearer", token)
            : null;
    }

    private async Task<(Course Course, Cohort Cohort, Session Session)> SeedHierarchyAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var slug = $"course-{Guid.NewGuid():N}";
        var course = await CatalogTestData.SeedCourseAsync(db, slug: slug);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id);
        var session = await CatalogTestData.SeedSessionAsync(db, cohort.Id);

        return (course, cohort, session);
    }

    [Fact]
    public async Task AdminRecordings_CRUD_WithUrl_And_WithStorageKey()
    {
        var (_, _, session) = await SeedHierarchyAsync();

        var adminToken = GenerateJwt("SuperAdmin", [
            Permissions.SessionsRead,
            Permissions.SessionsWrite,
            Permissions.SessionsDelete
        ]);
        SetAuthHeader(adminToken);

        // 1. Create with Url
        var createUrlRequest = new CreateRecordingRequest(
            Url: "https://storage.example.com/recordings/session-1.mp4",
            StorageKey: null,
            DurationSeconds: 3600);

        var createUrlResponse = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            createUrlRequest);

        createUrlResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdUrlDto = await createUrlResponse.Content.ReadFromJsonAsync<AdminRecordingDto>();
        createdUrlDto.Should().NotBeNull();
        createdUrlDto!.SessionId.Should().Be(session.Id);
        createdUrlDto.Url.Should().Be(createUrlRequest.Url);
        createdUrlDto.StorageKey.Should().BeNull();
        createdUrlDto.DurationSeconds.Should().Be(3600);

        // 2. Create with StorageKey
        var createKeyRequest = new CreateRecordingRequest(
            Url: null,
            StorageKey: "private/courses/rec-2.mp4",
            DurationSeconds: 1800);

        var createKeyResponse = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            createKeyRequest);

        createKeyResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdKeyDto = await createKeyResponse.Content.ReadFromJsonAsync<AdminRecordingDto>();
        createdKeyDto.Should().NotBeNull();
        createdKeyDto!.SessionId.Should().Be(session.Id);
        createdKeyDto.StorageKey.Should().Be(createKeyRequest.StorageKey);
        createdKeyDto.Url.Should().BeNull();
        createdKeyDto.DurationSeconds.Should().Be(1800);

        // 3. List recordings for session
        var listResponse = await _client.GetAsync($"/api/v1/admin/sessions/{session.Id}/recordings");
        listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var recordings = await listResponse.Content.ReadFromJsonAsync<List<AdminRecordingDto>>();
        recordings.Should().NotBeNull();
        recordings!.Should().HaveCount(2);

        // 4. Get by ID
        var getResponse = await _client.GetAsync($"/api/v1/admin/recordings/{createdUrlDto.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetchedDto = await getResponse.Content.ReadFromJsonAsync<AdminRecordingDto>();
        fetchedDto.Should().NotBeNull();
        fetchedDto!.Id.Should().Be(createdUrlDto.Id);

        // 5. Update
        var updateRequest = new UpdateRecordingRequest(
            Url: "https://storage.example.com/recordings/session-1-updated.mp4",
            StorageKey: null,
            DurationSeconds: 4000);

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/v1/admin/recordings/{createdUrlDto.Id}",
            updateRequest);

        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedDto = await updateResponse.Content.ReadFromJsonAsync<AdminRecordingDto>();
        updatedDto.Should().NotBeNull();
        updatedDto!.Url.Should().Be(updateRequest.Url);
        updatedDto.DurationSeconds.Should().Be(4000);

        // 6. Delete
        var deleteResponse = await _client.DeleteAsync($"/api/v1/admin/recordings/{createdUrlDto.Id}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 7. Verify 404 after delete
        var getAfterDelete = await _client.GetAsync($"/api/v1/admin/recordings/{createdUrlDto.Id}");
        getAfterDelete.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AdminRecordings_OneOfValidation_Fails_WhenBothOrNeitherProvided()
    {
        var (_, _, session) = await SeedHierarchyAsync();

        var adminToken = GenerateJwt("SuperAdmin", [Permissions.SessionsWrite]);
        SetAuthHeader(adminToken);

        // Neither Url nor StorageKey
        var neitherRequest = new CreateRecordingRequest(null, null, 100);
        var neitherResponse = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            neitherRequest);
        neitherResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Both Url and StorageKey
        var bothRequest = new CreateRecordingRequest(
            "https://storage.example.com/video.mp4",
            "private/recordings/video.mp4",
            100);
        var bothResponse = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            bothRequest);
        bothResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AdminRecordings_HttpsOnly_Validation()
    {
        var (_, _, session) = await SeedHierarchyAsync();

        var adminToken = GenerateJwt("SuperAdmin", [Permissions.SessionsWrite]);
        SetAuthHeader(adminToken);

        // HTTP (non-secure)
        var httpReq = new CreateRecordingRequest("http://storage.example.com/video.mp4", null, 100);
        var httpResp = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            httpReq);
        httpResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Invalid URI
        var invalidUriReq = new CreateRecordingRequest("not-a-valid-url", null, 100);
        var invalidUriResp = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            invalidUriReq);
        invalidUriResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AdminRecordings_StorageKeyValidation_RejectsTraversal_LeadingSlash_Backslash_AndPublicPrefix()
    {
        var (_, _, session) = await SeedHierarchyAsync();

        var adminToken = GenerateJwt("SuperAdmin", [Permissions.SessionsWrite]);
        SetAuthHeader(adminToken);

        // Path traversal (..)
        var traversalReq = new CreateRecordingRequest(null, "private/../secret/rec.mp4", 100);
        var traversalResp = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            traversalReq);
        traversalResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Leading slash
        var slashReq = new CreateRecordingRequest(null, "/private/rec.mp4", 100);
        var slashResp = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            slashReq);
        slashResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Backslash
        var backslashReq = new CreateRecordingRequest(null, "private\\rec.mp4", 100);
        var backslashResp = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            backslashReq);
        backslashResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Public prefix
        var publicReq = new CreateRecordingRequest(null, "public/recordings/rec.mp4", 100);
        var publicResp = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            publicReq);
        publicResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // PUBLIC prefix (case insensitive)
        var upperPublicReq = new CreateRecordingRequest(null, "PUBLIC/recordings/rec.mp4", 100);
        var upperPublicResp = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            upperPublicReq);
        upperPublicResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AdminRecordings_SessionDelete_BlockedWhileHasRecordings_ThenAllowedWhenDeleted()
    {
        var (_, _, session) = await SeedHierarchyAsync();

        var adminToken = GenerateJwt("SuperAdmin", [
            Permissions.SessionsRead,
            Permissions.SessionsWrite,
            Permissions.SessionsDelete
        ]);
        SetAuthHeader(adminToken);

        // Add a recording to the session
        var createResponse = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            new CreateRecordingRequest("https://storage.example.com/session.mp4", null, 3600));
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var recording = await createResponse.Content.ReadFromJsonAsync<AdminRecordingDto>();
        recording.Should().NotBeNull();

        // Attempt to delete session -> 409 Conflict
        var deleteSessionResponse = await _client.DeleteAsync($"/api/v1/admin/sessions/{session.Id}");
        deleteSessionResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var problem = await deleteSessionResponse.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Session.HasRecordings");

        // Delete recording
        var deleteRecordingResponse = await _client.DeleteAsync($"/api/v1/admin/recordings/{recording!.Id}");
        deleteRecordingResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Delete session again -> 204 NoContent
        var deleteSessionRetryResponse = await _client.DeleteAsync($"/api/v1/admin/sessions/{session.Id}");
        deleteSessionRetryResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AdminRecordings_Authorization_NonAdminForbidden_AnonymousUnauthorized()
    {
        var (_, _, session) = await SeedHierarchyAsync();

        // 1. Anonymous -> 401 Unauthorized
        SetAuthHeader(null);
        var anonGet = await _client.GetAsync($"/api/v1/admin/sessions/{session.Id}/recordings");
        anonGet.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var anonPost = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            new CreateRecordingRequest("https://storage.example.com/rec.mp4", null, 100));
        anonPost.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Non-admin (no session permissions) -> 403 Forbidden
        var studentToken = GenerateJwt("Student", ["courses.read"]);
        SetAuthHeader(studentToken);

        var studentGet = await _client.GetAsync($"/api/v1/admin/sessions/{session.Id}/recordings");
        studentGet.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var studentPost = await _client.PostAsJsonAsync(
            $"/api/v1/admin/sessions/{session.Id}/recordings",
            new CreateRecordingRequest("https://storage.example.com/rec.mp4", null, 100));
        studentPost.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
