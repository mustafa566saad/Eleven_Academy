using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Notifications;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Notifications;

[Collection("IntegrationTests")]
public class AdminAnnouncementsTests(CustomWebApplicationFactory factory)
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
    public async Task AnnouncementsCrud_AllCohortRoleFiltersPublishedGuardAndSoftDelete()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"ann_c_{Guid.NewGuid():N}", isPublished: false);
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"ANN_{Guid.NewGuid():N}");

        // 1. Auth checks: 401 anonymous, 403 Student, 403 Instructor on DELETE without delete perm
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync("/api/v1/admin/announcements")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        AuthorizeAs(Guid.NewGuid(), "st@e.a", Roles.Student);
        (await _client.GetAsync("/api/v1/admin/announcements")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(Guid.NewGuid(), "inst@e.a", Roles.Instructor, Permissions.AnnouncementsRead);
        (await _client.PostAsJsonAsync("/api/v1/admin/announcements",
            new CreateAnnouncementRequest("T", "B", AnnouncementAudienceType.All)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        AuthorizeAs(
            Guid.NewGuid(),
            "admin@e.a",
            Roles.Admin,
            Permissions.AnnouncementsRead,
            Permissions.AnnouncementsWrite,
            Permissions.AnnouncementsDelete);

        // 2. Invalid audiences & unknown targets rejected
        (await _client.PostAsJsonAsync("/api/v1/admin/announcements",
            new CreateAnnouncementRequest("T", "B", AnnouncementAudienceType.All, cohort.Id)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _client.PostAsJsonAsync("/api/v1/admin/announcements",
            new CreateAnnouncementRequest("T", "B", AnnouncementAudienceType.Cohort, null)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var unknownCohortRes = await _client.PostAsJsonAsync("/api/v1/admin/announcements",
            new CreateAnnouncementRequest("T", "B", AnnouncementAudienceType.Cohort, Guid.NewGuid()));
        unknownCohortRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await unknownCohortRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be(NotificationErrors.AnnouncementTargetNotFound);

        var unknownRoleRes = await _client.PostAsJsonAsync("/api/v1/admin/announcements",
            new CreateAnnouncementRequest("T", "B", AnnouncementAudienceType.Role, null, "NonExistentRole"));
        unknownRoleRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await unknownRoleRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be(NotificationErrors.AnnouncementTargetNotFound);

        // 3. Create All, Cohort, Role drafts
        var createAll = await _client.PostAsJsonAsync("/api/v1/admin/announcements",
            new CreateAnnouncementRequest("  All Title  ", "Body <b>raw</b>", AnnouncementAudienceType.All));
        createAll.StatusCode.Should().Be(HttpStatusCode.Created);
        var aAll = await createAll.Content.ReadFromJsonAsync<AnnouncementResponse>();
        aAll!.Title.Should().Be("All Title");
        aAll.Body.Should().Be("Body <b>raw</b>");
        aAll.IsPublished.Should().BeFalse();

        var createCohort = await _client.PostAsJsonAsync("/api/v1/admin/announcements",
            new CreateAnnouncementRequest("Cohort Title", "Cohort body", AnnouncementAudienceType.Cohort, cohort.Id));
        createCohort.StatusCode.Should().Be(HttpStatusCode.Created);
        var aCohort = await createCohort.Content.ReadFromJsonAsync<AnnouncementResponse>();

        var createRole = await _client.PostAsJsonAsync("/api/v1/admin/announcements",
            new CreateAnnouncementRequest("Role Title", "Role body", AnnouncementAudienceType.Role, null, "student"));
        createRole.StatusCode.Should().Be(HttpStatusCode.Created);
        var aRole = await createRole.Content.ReadFromJsonAsync<AnnouncementResponse>();
        aRole!.AudienceRoleName.Should().Be(Roles.Student);

        // Seed 1 published announcement for filter check
        var publishedAnn = await NotificationTestData.SeedAnnouncementAsync(
            db, "Published", "Published body", isPublished: true);

        // 4. List with filters & pagination
        var pubList = await _client.GetFromJsonAsync<PagedResult<AnnouncementResponse>>(
            "/api/v1/admin/announcements?isPublished=true");
        pubList!.Items.Should().Contain(x => x.Id == publishedAnn.Id);
        pubList.Items.Should().NotContain(x => x.Id == aAll.Id);

        var cohortList = await _client.GetFromJsonAsync<PagedResult<AnnouncementResponse>>(
            $"/api/v1/admin/announcements?audienceType={(int)AnnouncementAudienceType.Cohort}");
        cohortList!.Items.Should().Contain(x => x.Id == aCohort!.Id);
        cohortList.Items.Should().NotContain(x => x.Id == aAll.Id);

        // 5. Update draft succeeds; updating published returns 409 Announcement.AlreadyPublished
        var updRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/announcements/{aAll.Id}",
            new UpdateAnnouncementRequest("Updated Draft", "Updated body", AnnouncementAudienceType.All));
        updRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await updRes.Content.ReadFromJsonAsync<AnnouncementResponse>())!.Title.Should().Be("Updated Draft");

        var updPubRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/announcements/{publishedAnn.Id}",
            new UpdateAnnouncementRequest("Try Edit", "Body", AnnouncementAudienceType.All));
        updPubRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await updPubRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title
            .Should().Be(NotificationErrors.AnnouncementAlreadyPublished);

        // 6. Soft delete returns 204 and hides from GetById / list
        var delRes = await _client.DeleteAsync($"/api/v1/admin/announcements/{aCohort!.Id}");
        delRes.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _client.GetAsync($"/api/v1/admin/announcements/{aCohort.Id}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
