using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Sessions;

public class AdminSessionsIntegrationTests(CustomWebApplicationFactory factory)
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

    [Fact]
    public async Task AdminSessions_CRUD_PerType_Live_InPerson_Recorded()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.SessionsRead,
            Permissions.SessionsWrite,
            Permissions.SessionsDelete
        ]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"session-crud-{Guid.NewGuid():N}");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var cohort = await CatalogTestData.SeedCohortAsync(
            db,
            course.Id,
            code: $"SESS-{Guid.NewGuid():N}"[..10],
            status: CohortStatus.Open);

        var baseTime = DateTimeOffset.UtcNow.Date.AddDays(2).AddHours(10);

        // 1. Create Live session
        var liveReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/cohorts/{cohort.Id}/sessions")
        {
            Content = JsonContent.Create(new CreateSessionRequest(
                Title: "Live Intro Session",
                Description: "Kickoff call",
                Type: SessionType.Live,
                StartsAt: baseTime,
                EndsAt: baseTime.AddHours(2),
                MeetingLink: "https://meet.google.com/test-live-link"))
        };
        liveReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var liveRes = await _client.SendAsync(liveReq);
        liveRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var liveSession = await liveRes.Content.ReadFromJsonAsync<AdminSessionDto>();
        liveSession.Should().NotBeNull();
        liveSession!.Type.Should().Be(SessionType.Live);
        liveSession.MeetingLink.Should().Be("https://meet.google.com/test-live-link");

        // 2. Create InPerson session
        var inPersonReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/cohorts/{cohort.Id}/sessions")
        {
            Content = JsonContent.Create(new CreateSessionRequest(
                Title: "Lab Workshop",
                Description: "In person practical lab",
                Type: SessionType.InPerson,
                StartsAt: baseTime.AddDays(1),
                EndsAt: baseTime.AddDays(1).AddHours(3),
                Room: "Lab 402 - Campus B"))
        };
        inPersonReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var inPersonRes = await _client.SendAsync(inPersonReq);
        inPersonRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var inPersonSession = await inPersonRes.Content.ReadFromJsonAsync<AdminSessionDto>();
        inPersonSession.Should().NotBeNull();
        inPersonSession!.Type.Should().Be(SessionType.InPerson);
        inPersonSession.Room.Should().Be("Lab 402 - Campus B");

        // 3. Create Recorded session
        var recordedReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/cohorts/{cohort.Id}/sessions")
        {
            Content = JsonContent.Create(new CreateSessionRequest(
                Title: "Async Recorded Module",
                Description: "Prerecorded video",
                Type: SessionType.Recorded,
                StartsAt: baseTime.AddDays(2),
                EndsAt: baseTime.AddDays(2).AddHours(1)))
        };
        recordedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var recordedRes = await _client.SendAsync(recordedReq);
        recordedRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var recordedSession = await recordedRes.Content.ReadFromJsonAsync<AdminSessionDto>();
        recordedSession.Should().NotBeNull();
        recordedSession!.Type.Should().Be(SessionType.Recorded);
        recordedSession.MeetingLink.Should().BeNull();
        recordedSession.Room.Should().BeNull();

        // 4. List sessions for cohort
        var listReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/cohorts/{cohort.Id}/sessions");
        listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var listRes = await _client.SendAsync(listReq);
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessionsList = await listRes.Content.ReadFromJsonAsync<IReadOnlyList<AdminSessionDto>>();
        sessionsList.Should().NotBeNull();
        sessionsList!.Count.Should().Be(3);

        // 5. Get by ID
        var getReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/sessions/{liveSession.Id}");
        getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var getRes = await _client.SendAsync(getReq);
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await getRes.Content.ReadFromJsonAsync<AdminSessionDto>();
        fetched.Should().NotBeNull();
        fetched!.Id.Should().Be(liveSession.Id);

        // 6. Update session
        var updateReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/sessions/{liveSession.Id}")
        {
            Content = JsonContent.Create(new UpdateSessionRequest(
                Title: "Updated Live Session",
                Description: "Updated description",
                Type: SessionType.Live,
                StartsAt: baseTime,
                EndsAt: baseTime.AddHours(2),
                MeetingLink: "https://meet.google.com/updated-link",
                DisplayOrder: 1))
        };
        updateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var updateRes = await _client.SendAsync(updateReq);
        updateRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateRes.Content.ReadFromJsonAsync<AdminSessionDto>();
        updated!.Title.Should().Be("Updated Live Session");
        updated.MeetingLink.Should().Be("https://meet.google.com/updated-link");

        // 7. Delete session
        var delReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/sessions/{recordedSession.Id}");
        delReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var delRes = await _client.SendAsync(delReq);
        delRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 8. Verify deleted session returns 404
        var verifyReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/sessions/{recordedSession.Id}");
        verifyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var verifyRes = await _client.SendAsync(verifyReq);
        verifyRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AdminSessions_Validation_RuleErrors()
    {
        var adminToken = GenerateJwt(Roles.Admin, [Permissions.SessionsWrite]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"session-rules-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"RULE-{Guid.NewGuid():N}"[..10]);

        var baseTime = DateTimeOffset.UtcNow.Date.AddDays(2).AddHours(10);

        // 1. Live session missing meeting link
        var req1 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/cohorts/{cohort.Id}/sessions")
        {
            Content = JsonContent.Create(new CreateSessionRequest(
                Title: "Live No Link",
                Description: null,
                Type: SessionType.Live,
                StartsAt: baseTime,
                EndsAt: baseTime.AddHours(1),
                MeetingLink: null))
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res1 = await _client.SendAsync(req1);
        res1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var p1 = await res1.Content.ReadFromJsonAsync<ProblemDetails>();
        p1!.Title.Should().Be("Session.LiveMeetingLinkRequired");

        // 2. InPerson session missing room
        var req2 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/cohorts/{cohort.Id}/sessions")
        {
            Content = JsonContent.Create(new CreateSessionRequest(
                Title: "In Person No Room",
                Description: null,
                Type: SessionType.InPerson,
                StartsAt: baseTime,
                EndsAt: baseTime.AddHours(1),
                Room: ""))
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res2 = await _client.SendAsync(req2);
        res2.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var p2 = await res2.Content.ReadFromJsonAsync<ProblemDetails>();
        p2!.Title.Should().Be("Session.InPersonRoomRequired");

        // 3. Recorded session with meeting link
        var req3 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/cohorts/{cohort.Id}/sessions")
        {
            Content = JsonContent.Create(new CreateSessionRequest(
                Title: "Recorded with Link",
                Description: null,
                Type: SessionType.Recorded,
                StartsAt: baseTime,
                EndsAt: baseTime.AddHours(1),
                MeetingLink: "https://meet.google.com/should-not-be-here"))
        };
        req3.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res3 = await _client.SendAsync(req3);
        res3.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var p3 = await res3.Content.ReadFromJsonAsync<ProblemDetails>();
        p3!.Title.Should().Be("Session.RecordedHasNeither");

        // 4. Session ends before start
        var req4 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/cohorts/{cohort.Id}/sessions")
        {
            Content = JsonContent.Create(new CreateSessionRequest(
                Title: "Ends Before Start",
                Description: null,
                Type: SessionType.Recorded,
                StartsAt: baseTime,
                EndsAt: baseTime.AddHours(-1)))
        };
        req4.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res4 = await _client.SendAsync(req4);
        res4.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 5. Session outside cohort window (e.g. 5 months in future while cohort is 2 months)
        var req5 = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/admin/cohorts/{cohort.Id}/sessions")
        {
            Content = JsonContent.Create(new CreateSessionRequest(
                Title: "Outside Cohort Window",
                Description: null,
                Type: SessionType.Recorded,
                StartsAt: DateTimeOffset.UtcNow.AddMonths(6),
                EndsAt: DateTimeOffset.UtcNow.AddMonths(6).AddHours(2)))
        };
        req5.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res5 = await _client.SendAsync(req5);
        res5.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var p5 = await res5.Content.ReadFromJsonAsync<ProblemDetails>();
        p5!.Title.Should().Be("Session.OutsideCohortWindow");
    }

    [Fact]
    public async Task AdminSessions_Reorder_ScopedToOneCohort_AnotherCohortUntouched()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.SessionsRead,
            Permissions.SessionsWrite
        ]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"session-reorder-{Guid.NewGuid():N}");

        // Cohort A with sessions A1, A2, A3
        var cohortA = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH-A-{Guid.NewGuid():N}"[..10]);
        var sA1 = await CatalogTestData.SeedSessionAsync(db, cohortA.Id, title: "A1", displayOrder: 1);
        var sA2 = await CatalogTestData.SeedSessionAsync(db, cohortA.Id, title: "A2", displayOrder: 2);
        var sA3 = await CatalogTestData.SeedSessionAsync(db, cohortA.Id, title: "A3", displayOrder: 3);

        // Cohort B with sessions B1, B2
        var cohortB = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH-B-{Guid.NewGuid():N}"[..10]);
        var sB1 = await CatalogTestData.SeedSessionAsync(db, cohortB.Id, title: "B1", displayOrder: 1);
        var sB2 = await CatalogTestData.SeedSessionAsync(db, cohortB.Id, title: "B2", displayOrder: 2);

        // Reorder Cohort A to [A3, A1, A2]
        var reorderReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/cohorts/{cohortA.Id}/sessions/reorder")
        {
            Content = JsonContent.Create(new ReorderSessionsRequest([sA3.Id, sA1.Id, sA2.Id]))
        };
        reorderReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var reorderRes = await _client.SendAsync(reorderReq);
        reorderRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var reorderedA = await reorderRes.Content.ReadFromJsonAsync<IReadOnlyList<AdminSessionDto>>();
        reorderedA.Should().NotBeNull();
        reorderedA![0].Id.Should().Be(sA3.Id);
        reorderedA[0].DisplayOrder.Should().Be(1);
        reorderedA[1].Id.Should().Be(sA1.Id);
        reorderedA[1].DisplayOrder.Should().Be(2);
        reorderedA[2].Id.Should().Be(sA2.Id);
        reorderedA[2].DisplayOrder.Should().Be(3);

        // Verify Cohort B sessions remain completely untouched
        var listBReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/cohorts/{cohortB.Id}/sessions");
        listBReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var listBRes = await _client.SendAsync(listBReq);
        listBRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessionsB = await listBRes.Content.ReadFromJsonAsync<IReadOnlyList<AdminSessionDto>>();
        sessionsB![0].Id.Should().Be(sB1.Id);
        sessionsB[0].DisplayOrder.Should().Be(1);
        sessionsB[1].Id.Should().Be(sB2.Id);
        sessionsB[1].DisplayOrder.Should().Be(2);
    }

    [Fact]
    public async Task Cohort_Delete_BlockedWhenItHasSessions_AndAllowedAfterSessionsDeleted()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CohortsDelete,
            Permissions.SessionsDelete
        ]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"cohort-sess-del-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"CSESS-{Guid.NewGuid():N}"[..10]);
        var session = await CatalogTestData.SeedSessionAsync(db, cohort.Id, title: "Guarded Session");

        // 1. Deleting cohort fails with 409 Conflict (Cohort.HasSessions)
        var delCohortReq1 = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/cohorts/{cohort.Id}");
        delCohortReq1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var delCohortRes1 = await _client.SendAsync(delCohortReq1);
        delCohortRes1.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var problem = await delCohortRes1.Content.ReadFromJsonAsync<ProblemDetails>();
        problem!.Title.Should().Be("Cohort.HasSessions");

        // 2. Delete the session -> 204 NoContent
        var delSessionReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/sessions/{session.Id}");
        delSessionReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var delSessionRes = await _client.SendAsync(delSessionReq);
        delSessionRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 3. Deleting cohort now succeeds -> 204 NoContent
        var delCohortReq2 = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/cohorts/{cohort.Id}");
        delCohortReq2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var delCohortRes2 = await _client.SendAsync(delCohortReq2);
        delCohortRes2.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AdminSessions_Security_NonAdmin_403()
    {
        // 1. Anonymous -> 401
        var anonRes = await _client.GetAsync($"/api/v1/admin/cohorts/{Guid.NewGuid()}/sessions");
        anonRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Student without SessionsRead -> 403
        var studentToken = GenerateJwt(Roles.Student, [Permissions.CoursesRead]);
        var req = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/cohorts/{Guid.NewGuid()}/sessions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var res = await _client.SendAsync(req);
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
