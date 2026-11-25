using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Application.Auditing.DTOs;
using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Auditing;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Auditing;

[Collection("IntegrationTests")]
public class AdminAuditLogsTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();

    private string BuildJwt(Guid userId, string email, string role, params string[] permissions)
    {
        var jwt = _config.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, role)
        };
        claims.AddRange(permissions.Select(p => new Claim("permission", p)));

        var token = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private void AuthorizeAs(Guid userId, string email, string role, params string[] permissions)
    {
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", BuildJwt(userId, email, role, permissions));
    }

    [Fact]
    public async Task GetAuditLogs_AuthAndValidationChecks_ReturnExpectedErrors()
    {
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/admin/audit-logs")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        AuthorizeAs(Guid.NewGuid(), "st@e.a", Roles.Student);
        (await _client.GetAsync("/api/v1/admin/audit-logs")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "inst@e.a", Roles.Instructor);
        (await _client.GetAsync("/api/v1/admin/audit-logs")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "admin@e.a", Roles.Admin, Permissions.AuditRead);
        (await _client.GetAsync("/api/v1/admin/audit-logs?from=2026-06-10T00:00:00Z&to=2026-06-01T00:00:00Z"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetAuditLogs_FiltersAndOrdering_ReturnMatchingNewestFirst()
    {
        var adminId = Guid.NewGuid();
        AuthorizeAs(
            adminId,
            "audit_query_admin@e.a",
            Roles.Admin,
            Permissions.AuditRead,
            Permissions.AnnouncementsRead,
            Permissions.AnnouncementsWrite,
            Permissions.AnnouncementsDelete);

        var startWindow = DateTimeOffset.UtcNow.AddMinutes(-1);

        var createResp = await _client.PostAsJsonAsync(
            "/api/v1/admin/announcements",
            new CreateAnnouncementRequest("Query v1", "Body", AnnouncementAudienceType.All));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResp.Content.ReadFromJsonAsync<AnnouncementResponse>();
        var entityId = created!.Id.ToString();

        var updateResp = await _client.PutAsJsonAsync(
            $"/api/v1/admin/announcements/{created.Id}",
            new UpdateAnnouncementRequest("Query v2", "Body", AnnouncementAudienceType.All));
        updateResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var deleteResp = await _client.DeleteAsync($"/api/v1/admin/announcements/{created.Id}");
        deleteResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var endWindow = DateTimeOffset.UtcNow.AddMinutes(1);

        // 1. Filter by entityName (case-insensitive) + entityId -> 3 logs newest-first: Deleted, Updated, Created
        var byEntity = await _client.GetFromJsonAsync<PagedResult<AuditLogItemDto>>(
            $"/api/v1/admin/audit-logs?entityName=announcement&entityId={entityId}");
        byEntity.Should().NotBeNull();
        byEntity!.TotalCount.Should().Be(3);
        byEntity.Items.Select(i => i.Action).Should().ContainInOrder(
            AuditAction.Deleted,
            AuditAction.Updated,
            AuditAction.Created);
        byEntity.Items.Should().OnlyContain(i => i.ChangedBy == adminId.ToString());

        // 2. Filter by action=Updated + changedBy + from/to
        var fromStr = Uri.EscapeDataString(startWindow.ToString("O"));
        var toStr = Uri.EscapeDataString(endWindow.ToString("O"));
        var byAction = await _client.GetFromJsonAsync<PagedResult<AuditLogItemDto>>(
            $"/api/v1/admin/audit-logs?entityName={nameof(Announcement)}&entityId={entityId}&action=Updated&changedBy={adminId}&from={fromStr}&to={toStr}");
        byAction.Should().NotBeNull();
        byAction!.TotalCount.Should().Be(1);
        byAction.Items[0].Action.Should().Be(AuditAction.Updated);
    }
}
