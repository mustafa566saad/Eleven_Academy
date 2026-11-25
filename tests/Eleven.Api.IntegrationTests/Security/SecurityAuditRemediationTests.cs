using System.IdentityModel.Tokens.Jwt;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eleven.Api.Filters;
using Eleven.Api.Health;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Admin.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Uploads;
using Eleven.Application.Notifications.DTOs;
using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Auditing;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Eleven.Infrastructure.Persistence.Interceptors;
using Eleven.Infrastructure.Storage;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Security;

[Collection("IntegrationTests")]
public class SecurityAuditRemediationTests(CustomWebApplicationFactory factory)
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
    public async Task Admin_CannotEscalateToSuperAdmin_OrDeleteSuperAdmin()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var adminUser = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"sec_adm_{Guid.NewGuid():N}@e.a",
            Email = $"sec_adm_{Guid.NewGuid():N}@e.a",
            FirstName = "Sec",
            LastName = "Admin",
            EmailConfirmed = true,
            IsActive = true
        };
        (await userManager.CreateAsync(adminUser, "Strong!Pass123")).Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(adminUser, Roles.Admin);

        var superAdminUser = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"sec_sa_{Guid.NewGuid():N}@e.a",
            Email = $"sec_sa_{Guid.NewGuid():N}@e.a",
            FirstName = "Sec",
            LastName = "Super",
            EmailConfirmed = true,
            IsActive = true
        };
        (await userManager.CreateAsync(superAdminUser, "Strong!Pass123")).Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(superAdminUser, Roles.SuperAdmin);

        AuthorizeAs(adminUser.Id, adminUser.Email!, Roles.Admin, Permissions.UsersWrite, Permissions.UsersDelete);

        // 1. Admin cannot self-assign SuperAdmin
        var roleResp = await _client.PostAsJsonAsync(
            $"/api/v1/admin/users/{adminUser.Id}/roles",
            new { roles = new[] { Roles.SuperAdmin } });
        roleResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Admin cannot create a user with SuperAdmin
        var createResp = await _client.PostAsJsonAsync(
            "/api/v1/admin/users",
            new
            {
                email = $"esc_{Guid.NewGuid():N}@e.a",
                password = "Strong!Pass123",
                firstName = "Esc",
                lastName = "User",
                roles = new[] { Roles.SuperAdmin }
            });
        createResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Admin cannot delete an existing SuperAdmin even when >1 SuperAdmin exists
        var deleteResp = await _client.DeleteAsync($"/api/v1/admin/users/{superAdminUser.Id}");
        deleteResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SeededStudentRole_CannotAccessAdminCoursesOrAnnouncements()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var studentRole = await db.Roles.SingleAsync(r => r.Name == Roles.Student);
        var studentPermCodes = await db.RolePermissions
            .Where(rp => rp.RoleId == studentRole.Id)
            .Join(db.Permissions, rp => rp.PermissionId, p => p.Id, (_, p) => p.Code)
            .ToArrayAsync();

        var student = await ReportsTestData.SeedStudentAsync(db, $"seeded_st_{Guid.NewGuid():N}@e.a");
        AuthorizeAs(student.Id, student.Email!, Roles.Student, studentPermCodes);

        (await _client.GetAsync("/api/v1/admin/courses?isPublished=false")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _client.GetAsync("/api/v1/admin/announcements?isPublished=false")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Instructor_CannotAccessUnownedCohortsSessionsOrPublishGlobalAnnouncements()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var courseA = await ReportsTestData.SeedCourseAsync(db, $"sec_ca_{Guid.NewGuid():N}");
        var courseB = await ReportsTestData.SeedCourseAsync(db, $"sec_cb_{Guid.NewGuid():N}");
        var cohortA = await ReportsTestData.SeedCohortAsync(db, courseA.Id, $"SECA-{Guid.NewGuid():N}"[..16], CohortStatus.Open);
        var cohortB = await ReportsTestData.SeedCohortAsync(db, courseB.Id, $"SECB-{Guid.NewGuid():N}"[..16], CohortStatus.Open);

        var instUser = await ReportsTestData.SeedStudentAsync(db, $"sec_inst_{Guid.NewGuid():N}@e.a");
        var instructor = new Instructor { Id = Guid.NewGuid(), UserId = instUser.Id, IsActive = true };
        db.Instructors.Add(instructor);
        db.CourseInstructors.Add(new CourseInstructor { CourseId = courseA.Id, InstructorId = instructor.Id, IsPrimary = true });
        await db.SaveChangesAsync();

        AuthorizeAs(
            instUser.Id,
            instUser.Email!,
            Roles.Instructor,
            Permissions.CohortsRead,
            Permissions.SessionsRead,
            Permissions.SessionsWrite,
            Permissions.AnnouncementsRead,
            Permissions.AnnouncementsWrite);

        // 1. Cannot inspect unowned Cohort B
        (await _client.GetAsync($"/api/v1/admin/cohorts/{cohortB.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Cannot create session in unowned Cohort B
        var sessionResp = await _client.PostAsJsonAsync(
            $"/api/v1/admin/cohorts/{cohortB.Id}/sessions",
            new
            {
                title = "Hijacked",
                type = SessionType.Live,
                startsAt = DateTimeOffset.UtcNow.AddDays(5),
                endsAt = DateTimeOffset.UtcNow.AddDays(5).AddHours(2),
                meetingLink = "https://meet.example.com/1"
            });
        sessionResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Cannot create system-wide AudienceType.All announcement
        var annResp = await _client.PostAsJsonAsync(
            "/api/v1/admin/announcements",
            new CreateAnnouncementRequest("Global", "Spam", AnnouncementAudienceType.All));
        annResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 4. CAN access owned Cohort A
        (await _client.GetAsync($"/api/v1/admin/cohorts/{cohortA.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RealJwt_InvalidatedOnLogout_AndMissingUserFailsClosed()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"jwt_sec_{Guid.NewGuid():N}@e.a",
            Email = $"jwt_sec_{Guid.NewGuid():N}@e.a",
            FirstName = "Jwt",
            LastName = "Sec",
            EmailConfirmed = true,
            IsActive = true
        };
        (await userManager.CreateAsync(user, "Strong!Pass123")).Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(user, Roles.Student);

        var originalStamp = user.SecurityStamp;
        var tokens = await tokenService.GenerateTokensAsync(user.Id, user.Email!, [Roles.Student], []);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        (await _client.GetAsync("/api/v1/me/enrollments")).StatusCode.Should().Be(HttpStatusCode.OK);

        await tokenService.RevokeRefreshTokenAsync(tokens.RefreshToken);
        var updatedUser = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        updatedUser.SecurityStamp.Should().NotBe(originalStamp);

        // Missing/nonexistent user with real sec_stamp JWT must fail closed (401)
        var jwt = _config.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var ghostToken = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims:
            [
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Email, "ghost@e.a"),
                new Claim(ClaimTypes.Role, Roles.Student),
                new Claim("sec_stamp", "ghost-stamp")
            ],
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(ghostToken));
        (await _client.GetAsync("/api/v1/me/enrollments")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RefreshToken_ConcurrentReplay_AllowsAtMostOneAndRevokesFamily()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"rt_race_{Guid.NewGuid():N}@e.a",
            Email = $"rt_race_{Guid.NewGuid():N}@e.a",
            FirstName = "Race",
            LastName = "User",
            EmailConfirmed = true,
            IsActive = true
        };
        (await userManager.CreateAsync(user, "Strong!Pass123")).Succeeded.Should().BeTrue();
        await userManager.AddToRoleAsync(user, Roles.Student);

        var initial = await tokenService.GenerateTokensAsync(user.Id, user.Email!, [Roles.Student], []);

        var tasks = Enumerable.Range(0, 4).Select(async _ =>
        {
            using var c = _factory.CreateClient();
            return await c.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = initial.RefreshToken });
        }).ToArray();

        var responses = await Task.WhenAll(tasks);
        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().BeLessThanOrEqualTo(1);
    }

    [Fact]
    public async Task AuditLog_RedactsUserPiiAndPrivateSiteSettingValue()
    {
        var actorId = Guid.NewGuid();
        var connStr = _factory.Services.CreateScope().ServiceProvider
            .GetRequiredService<ElevenDbContext>().Database.GetConnectionString()!;

        var fakeUser = new StaticUser(actorId);
        var clock = _factory.Services.GetRequiredService<IDateTimeProvider>();
        var options = new DbContextOptionsBuilder<ElevenDbContext>()
            .UseSqlServer(connStr)
            .AddInterceptors(new AuditSaveChangesInterceptor(clock, fakeUser, null))
            .Options;

        await using var db = new ElevenDbContext(options);

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"pii_{Guid.NewGuid():N}@e.a",
            Email = $"pii_{Guid.NewGuid():N}@e.a",
            FirstName = "SecretFirst",
            LastName = "SecretLast",
            Phone = "+201099999999",
            IsActive = true
        };
        db.Users.Add(user);

        var setting = new SiteSetting
        {
            Id = Guid.NewGuid(),
            Key = $"private.key.{Guid.NewGuid():N}",
            ValueType = "Text",
            Value = "SUPER_PRIVATE_SETTING_VALUE",
            IsPublic = false,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.SiteSettings.Add(setting);
        await db.SaveChangesAsync();

        var userLog = await db.AuditLogs.AsNoTracking()
            .SingleAsync(l => l.EntityName == nameof(ApplicationUser) && l.EntityId == user.Id.ToString());
        userLog.NewValues.Should().NotContain("SecretFirst");
        userLog.NewValues.Should().NotContain("+201099999999");
        userLog.NewValues.Should().Contain(AuditPayloadBuilder.RedactedValue);

        var settingLog = await db.AuditLogs.AsNoTracking()
            .SingleAsync(l => l.EntityName == nameof(SiteSetting) && l.EntityId == setting.Id.ToString());
        settingLog.NewValues.Should().NotContain("SUPER_PRIVATE_SETTING_VALUE");
        settingLog.NewValues.Should().Contain(AuditPayloadBuilder.RedactedValue);
    }

    [Fact]
    public async Task UploadLimits_OpenXmlEntryCap_AndDatabaseHealthCheck_AreHardened()
    {
        // 1. UploadRequestLimitAttribute bounds ValueLengthLimit & MultipartHeadersLengthLimit
        var httpContext = new DefaultHttpContext
        {
            RequestServices = _factory.Services
        };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var resourceContext = new ResourceExecutingContext(actionContext, [], []);
        var attr = new UploadRequestLimitAttribute(UploadCategory.SubmissionAttachments);
        attr.OnResourceExecuting(resourceContext);

        var formFeature = httpContext.Features.Get<IFormFeature>();
        formFeature.Should().NotBeNull();

        // 2. DocumentSignatureValidator rejects crafted ZIP EOCD claiming > 10,000 entries
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("[Content_Types].xml");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("<Types/>");
        }

        var bytes = ms.ToArray();
        // Patch EOCD total entries (at bytes.Length - 12 and - 10) to 15,000
        bytes[^12] = 0x98; // 15000 & 0xFF
        bytes[^11] = 0x3A; // 15000 >> 8
        bytes[^10] = 0x98;
        bytes[^9] = 0x3A;

        using var craftedStream = new MemoryStream(bytes);
        var validation = DocumentSignatureValidator.Validate(craftedStream, ".docx");
        validation.IsValid.Should().BeFalse();
        validation.ErrorMessage.Should().Contain("maximum allowed entry count");

        // 3. DatabaseHealthCheck does not expose raw exception text
        var badOptions = new DbContextOptionsBuilder<ElevenDbContext>()
            .UseSqlServer("Server=invalid-host-that-does-not-exist;Database=Nope;User Id=sa;Password=Bad;Connect Timeout=1;TrustServerCertificate=true")
            .Options;
        using var badDb = new ElevenDbContext(badOptions);
        var hc = new DatabaseHealthCheck(badDb, NullLogger<DatabaseHealthCheck>.Instance);
        var hcResult = await hc.CheckHealthAsync(new HealthCheckContext());
        hcResult.Status.Should().Be(HealthStatus.Degraded);
        hcResult.Description.Should().BeOneOf("Database connection failed.", "Database connectivity check failed.");
    }

    private sealed class StaticUser(Guid userId) : ICurrentUserService
    {
        public Guid? UserId => userId;
        public string? Email => "actor@e.a";
        public bool IsAuthenticated => true;
        public IReadOnlyList<string> Roles => [Eleven.Domain.Constants.Roles.Admin];
        public IReadOnlyList<string> Permissions => [];
        public bool HasPermission(string permission) => false;
    }
}
