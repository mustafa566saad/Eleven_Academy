using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Cohorts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Cohorts;

public class AdminCohortsIntegrationTests(CustomWebApplicationFactory factory)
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
    public async Task AdminCohorts_CRUD_Lifecycle_Succeeds()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CoursesRead,
            Permissions.CoursesWrite,
            Permissions.CohortsRead,
            Permissions.CohortsWrite,
            Permissions.CohortsDelete
        ]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var slug = $"cohort-crud-{Guid.NewGuid():N}";
        var course = await CatalogTestData.SeedCourseAsync(db, slug: slug);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var createRequest = new CreateCohortRequest(
            CourseId: course.Id,
            Code: $"COH-{Guid.NewGuid():N}"[..12],
            StartDate: today,
            EndDate: today.AddMonths(1),
            Capacity: 25,
            Status: CohortStatus.Draft,
            Location: "Online Live",
            Notes: "Testing CRUD");

        // 1. Create Cohort
        var postReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/cohorts")
        {
            Content = JsonContent.Create(createRequest)
        };
        postReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var postRes = await _client.SendAsync(postReq);
        postRes.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await postRes.Content.ReadFromJsonAsync<CohortDto>();
        created.Should().NotBeNull();
        created!.Id.Should().NotBeEmpty();
        created.CourseId.Should().Be(course.Id);
        created.Capacity.Should().Be(25);
        created.EnrolledCount.Should().Be(0);
        created.AvailableSeats.Should().Be(25);
        created.Status.Should().Be(CohortStatus.Draft);

        // 2. Get Cohort by ID
        var getReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/cohorts/{created.Id}");
        getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var getRes = await _client.SendAsync(getReq);
        getRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var fetched = await getRes.Content.ReadFromJsonAsync<CohortDto>();
        fetched.Should().NotBeNull();
        fetched!.Id.Should().Be(created.Id);

        // 3. List Cohorts filtered by CourseId
        var listReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/cohorts?courseId={course.Id}");
        listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var listRes = await _client.SendAsync(listReq);
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = await listRes.Content.ReadFromJsonAsync<PagedResult<CohortDto>>();
        list.Should().NotBeNull();
        list!.Items.Should().Contain(c => c.Id == created.Id);

        // 4. Update Cohort (EnrolledCount is never modified by API)
        var updateRequest = new UpdateCohortRequest(
            CourseId: course.Id,
            Code: created.Code,
            StartDate: today,
            EndDate: today.AddMonths(2),
            Capacity: 30,
            Status: CohortStatus.Open,
            Location: "Hybrid",
            Notes: "Updated notes");

        var putReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/cohorts/{created.Id}")
        {
            Content = JsonContent.Create(updateRequest)
        };
        putReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var putRes = await _client.SendAsync(putReq);
        putRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await putRes.Content.ReadFromJsonAsync<CohortDto>();
        updated.Should().NotBeNull();
        updated!.Capacity.Should().Be(30);
        updated.AvailableSeats.Should().Be(30);
        updated.Status.Should().Be(CohortStatus.Open);
        updated.Location.Should().Be("Hybrid");

        // 5. Delete Cohort
        var delReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/cohorts/{created.Id}");
        delReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var delRes = await _client.SendAsync(delReq);
        delRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 6. Verify NotFound after deletion
        var verifyReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/cohorts/{created.Id}");
        verifyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var verifyRes = await _client.SendAsync(verifyReq);
        verifyRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AdminCohorts_Validation_RejectsInvalidDatesAndCapacity()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CohortsWrite
        ]);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. EndDate before StartDate
        var badDatesRequest = new CreateCohortRequest(
            CourseId: Guid.NewGuid(),
            Code: "COH-BADDATE",
            StartDate: today,
            EndDate: today.AddDays(-1),
            Capacity: 10);

        var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/cohorts")
        {
            Content = JsonContent.Create(badDatesRequest)
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var res1 = await _client.SendAsync(req1);
        res1.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 2. Capacity < 1
        var badCapacityRequest = new CreateCohortRequest(
            CourseId: Guid.NewGuid(),
            Code: "COH-BADCAP",
            StartDate: today,
            EndDate: today.AddDays(10),
            Capacity: 0);

        var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/cohorts")
        {
            Content = JsonContent.Create(badCapacityRequest)
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var res2 = await _client.SendAsync(req2);
        res2.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AdminCohorts_Update_CapacityBelowEnrolled_ReturnsValidationProblem()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CohortsRead,
            Permissions.CohortsWrite
        ]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"cap-below-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"CAP-{Guid.NewGuid():N}"[..10], enrolledCount: 15, capacity: 20);

        var updateRequest = new UpdateCohortRequest(
            CourseId: course.Id,
            Code: cohort.Code,
            StartDate: cohort.StartDate,
            EndDate: cohort.EndDate,
            Capacity: 10, // Below enrolledCount (15)
            Status: CohortStatus.Open);

        var req = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/cohorts/{cohort.Id}")
        {
            Content = JsonContent.Create(updateRequest)
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var res = await _client.SendAsync(req);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await res.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Cohort.CapacityBelowEnrolled");
    }

    [Fact]
    public async Task Cohort_Delete_BlockedWhenItHasEnrollments()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CohortsDelete
        ]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"enr-del-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"ENR-{Guid.NewGuid():N}"[..10], enrolledCount: 5, capacity: 20);

        var req = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/cohorts/{cohort.Id}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var res = await _client.SendAsync(req);
        res.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var problem = await res.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Cohort.HasEnrollments");
    }

    [Fact]
    public async Task Course_Delete_BlockedWhenItHasCohorts_AndAllowedAfterCohortDeleted()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CoursesDelete,
            Permissions.CohortsDelete
        ]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"crs-guard-{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"CGUARD-{Guid.NewGuid():N}"[..10], enrolledCount: 0, capacity: 20);

        // 1. Attempt to delete course while cohort exists -> 409 Conflict
        var delCourseReq1 = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/courses/{course.Id}");
        delCourseReq1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var delCourseRes1 = await _client.SendAsync(delCourseReq1);
        delCourseRes1.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var problem = await delCourseRes1.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.Should().NotBeNull();
        problem!.Title.Should().Be("Course.HasCohorts");

        // 2. Delete the cohort -> 204 NoContent
        var delCohortReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/cohorts/{cohort.Id}");
        delCohortReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var delCohortRes = await _client.SendAsync(delCohortReq);
        delCohortRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 3. Retry delete course -> 204 NoContent
        var delCourseReq2 = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/courses/{course.Id}");
        delCourseReq2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var delCourseRes2 = await _client.SendAsync(delCourseReq2);
        delCourseRes2.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AdminCohorts_Security_Anonymous_401_NonAdmin_403()
    {
        // 1. Anonymous request -> 401
        var anonRes = await _client.GetAsync("/api/v1/admin/cohorts");
        anonRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. User without CohortsRead permission -> 403
        var nonAdminToken = GenerateJwt(Roles.Student, [Permissions.CoursesRead]);
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/cohorts");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", nonAdminToken);

        var res = await _client.SendAsync(req);
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
