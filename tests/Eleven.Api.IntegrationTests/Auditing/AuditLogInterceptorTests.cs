using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Auditing;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Eleven.Infrastructure.Persistence.Interceptors;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Auditing;

[Collection("IntegrationTests")]
public class AuditLogInterceptorTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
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
    public async Task AdminCrud_WritesCreatedUpdatedAndDeletedAuditLogsAndPopulatesIAuditable()
    {
        var adminId = Guid.NewGuid();
        AuthorizeAs(
            adminId,
            "audit_admin@eleven.academy",
            Roles.Admin,
            Permissions.AnnouncementsRead,
            Permissions.AnnouncementsWrite,
            Permissions.AnnouncementsDelete);

        // 1. POST -> Created AuditLog + IAuditable.CreatedBy
        var createResp = await _client.PostAsJsonAsync(
            "/api/v1/admin/announcements",
            new CreateAnnouncementRequest("Audit Title v1", "Initial body", AnnouncementAudienceType.All));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResp.Content.ReadFromJsonAsync<AnnouncementResponse>();
        created.Should().NotBeNull();
        var entityId = created!.Id.ToString();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var entity = await db.Announcements.AsNoTracking().SingleAsync(a => a.Id == created.Id);
            entity.CreatedBy.Should().Be(adminId.ToString());

            var createdLog = await db.AuditLogs
                .AsNoTracking()
                .SingleAsync(l => l.EntityName == nameof(Announcement) && l.EntityId == entityId && l.Action == AuditAction.Created);

            createdLog.ChangedBy.Should().Be(adminId.ToString());
            createdLog.OldValues.Should().BeNull();
            createdLog.NewValues.Should().NotBeNull();
            using var doc = JsonDocument.Parse(createdLog.NewValues!);
            doc.RootElement.GetProperty("title").GetString().Should().Be("Audit Title v1");
        }

        // 2. PUT -> Updated AuditLog with ONLY changed fields + IAuditable.UpdatedBy
        var updateResp = await _client.PutAsJsonAsync(
            $"/api/v1/admin/announcements/{created.Id}",
            new UpdateAnnouncementRequest("Audit Title v2", "Initial body", AnnouncementAudienceType.All));
        updateResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var entity = await db.Announcements.AsNoTracking().SingleAsync(a => a.Id == created.Id);
            entity.UpdatedBy.Should().Be(adminId.ToString());

            var updatedLog = await db.AuditLogs
                .AsNoTracking()
                .SingleAsync(l => l.EntityName == nameof(Announcement) && l.EntityId == entityId && l.Action == AuditAction.Updated);

            updatedLog.ChangedBy.Should().Be(adminId.ToString());
            using var oldDoc = JsonDocument.Parse(updatedLog.OldValues!);
            using var newDoc = JsonDocument.Parse(updatedLog.NewValues!);
            oldDoc.RootElement.GetProperty("title").GetString().Should().Be("Audit Title v1");
            newDoc.RootElement.GetProperty("title").GetString().Should().Be("Audit Title v2");
            // Unchanged Body should NOT appear in the diff
            newDoc.RootElement.TryGetProperty("body", out _).Should().BeFalse();
        }

        // 3. DELETE (soft delete) -> Deleted AuditLog with OldValues populated
        var deleteResp = await _client.DeleteAsync($"/api/v1/admin/announcements/{created.Id}");
        deleteResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var deletedLog = await db.AuditLogs
                .AsNoTracking()
                .SingleAsync(l => l.EntityName == nameof(Announcement) && l.EntityId == entityId && l.Action == AuditAction.Deleted);

            deletedLog.ChangedBy.Should().Be(adminId.ToString());
            deletedLog.OldValues.Should().NotBeNull();
            deletedLog.NewValues.Should().BeNull();
            using var oldDoc = JsonDocument.Parse(deletedLog.OldValues!);
            oldDoc.RootElement.GetProperty("title").GetString().Should().Be("Audit Title v2");
        }
    }

    [Fact]
    public async Task UserPasswordUpdate_RedactsPasswordHash_AndRollbackLeavesNoOrphanAuditLogs()
    {
        var actorId = Guid.NewGuid();
        var connStr = _factory.Services.CreateScope().ServiceProvider
            .GetRequiredService<ElevenDbContext>().Database.GetConnectionString()!;

        var fakeUser = new StaticCurrentUserService(actorId);
        var clock = _factory.Services.GetRequiredService<IDateTimeProvider>();
        var interceptor = new AuditSaveChangesInterceptor(clock, fakeUser, null);

        var options = new DbContextOptionsBuilder<ElevenDbContext>()
            .UseSqlServer(connStr)
            .AddInterceptors(interceptor)
            .Options;

        await using var db = new ElevenDbContext(options);

        // 1. User creation/password update must redact PasswordHash
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"audit_u_{Guid.NewGuid():N}@e.a",
            NormalizedUserName = $"AUDIT_U_{Guid.NewGuid():N}@E.A",
            Email = $"audit_u_{Guid.NewGuid():N}@e.a",
            NormalizedEmail = $"AUDIT_U_{Guid.NewGuid():N}@E.A",
            FirstName = "Audit",
            LastName = "User",
            PasswordHash = "SUPER_SECRET_HASH_12345",
            SecurityStamp = "STAMP_1",
            IsActive = true
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        user.PasswordHash = "NEW_SUPER_SECRET_HASH_67890";
        await db.SaveChangesAsync();

        var userLogs = await db.AuditLogs
            .AsNoTracking()
            .Where(l => l.EntityName == nameof(ApplicationUser) && l.EntityId == user.Id.ToString())
            .ToListAsync();

        userLogs.Should().HaveCount(2);
        foreach (var log in userLogs)
        {
            (log.OldValues ?? string.Empty).Should().NotContain("SUPER_SECRET_HASH");
            (log.NewValues ?? string.Empty).Should().NotContain("SUPER_SECRET_HASH");
            (log.NewValues ?? string.Empty).Should().Contain(AuditPayloadBuilder.RedactedValue);
        }

        // 2. Rolled-back transaction must NOT leave orphan AuditLog rows
        var rolledBackCourseId = Guid.NewGuid();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.Courses.Add(new Course
            {
                Id = rolledBackCourseId,
                Slug = $"rollback_{Guid.NewGuid():N}",
                IsPublished = false
            });
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        }

        var orphanLogs = await db.AuditLogs
            .AsNoTracking()
            .Where(l => l.EntityId == rolledBackCourseId.ToString())
            .ToListAsync();

        orphanLogs.Should().BeEmpty();
    }

    private sealed class StaticCurrentUserService(Guid userId) : ICurrentUserService
    {
        public Guid? UserId => userId;
        public string? Email => "actor@eleven.academy";
        public bool IsAuthenticated => true;
        public IReadOnlyList<string> Roles => [Eleven.Domain.Constants.Roles.Admin];
        public IReadOnlyList<string> Permissions => [];
        public bool HasPermission(string permission) => false;
    }
}
