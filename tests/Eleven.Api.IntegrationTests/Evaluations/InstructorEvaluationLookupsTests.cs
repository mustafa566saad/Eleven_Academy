using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Evaluations;

[Collection("IntegrationTests")]
public class InstructorEvaluationLookupsTests(CustomWebApplicationFactory factory)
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
    public async Task Lookups_RubricsAndStudentsFilteringFallbackAndAuth()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (course, cohort, instructorUser, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (otherInstructor, _) = await PortalTestData.CreateInstructorUserAsync(db);

        // Rubrics: 1 active (with 2 active criteria + 1 inactive criterion), 1 inactive rubric
        var activeRubric = await EvaluationTestData.SeedRubricAsync(db, course.Id, "Active Rubric", isActive: true);
        var inactiveRubric = await EvaluationTestData.SeedRubricAsync(db, course.Id, "Inactive Rubric", isActive: false);
        await EvaluationTestData.SeedCriterionAsync(db, inactiveRubric.Id);

        var c1 = await EvaluationTestData.SeedCriterionAsync(
            db, activeRubric.Id, 10m, arName: "الوضوح", enName: "Clarity", isActive: true, displayOrder: 1);
        var c2 = await EvaluationTestData.SeedCriterionAsync(
            db, activeRubric.Id, 20m, arName: "فقط عربي", enName: null, isActive: true, displayOrder: 2);
        await EvaluationTestData.SeedCriterionAsync(
            db, activeRubric.Id, 15m, arName: "معطل", enName: "Disabled", isActive: false, displayOrder: 3);

        // Students: Active, Completed (included); Suspended, Cancelled (excluded)
        var (activeSt, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort.Id, plan.Id, EnrollmentStatus.Active, "Zara", "Active");
        var (completedSt, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort.Id, plan.Id, EnrollmentStatus.Completed, "Adam", "Completed");
        _ = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort.Id, plan.Id, EnrollmentStatus.Suspended, "Sam", "Suspended");
        _ = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort.Id, plan.Id, EnrollmentStatus.Cancelled, "Carl", "Cancelled");

        // 1. Anonymous -> 401
        _client.DefaultRequestHeaders.Authorization = null;
        (await _client.GetAsync($"/api/v1/instructor/cohorts/{cohort.Id}/rubrics"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.GetAsync($"/api/v1/instructor/cohorts/{cohort.Id}/students"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 2. Student -> 403
        AuthorizeAs(activeSt.Id, activeSt.Email!, Roles.Student);
        (await _client.GetAsync($"/api/v1/instructor/cohorts/{cohort.Id}/rubrics"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Non-owner instructor -> 403 Access.NotCohortInstructor
        AuthorizeAs(otherInstructor.Id, otherInstructor.Email!, Roles.Instructor, Permissions.EvaluationsManage);
        var otherRes = await _client.GetAsync($"/api/v1/instructor/cohorts/{cohort.Id}/rubrics");
        otherRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await otherRes.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be("Access.NotCohortInstructor");

        // 4. Owner instructor -> /rubrics?lang=en excludes inactive rubric/criteria and falls back to ar
        AuthorizeAs(instructorUser.Id, instructorUser.Email!, Roles.Instructor, Permissions.EvaluationsManage);
        var rubrics = await _client.GetFromJsonAsync<List<CohortRubricLookupDto>>(
            $"/api/v1/instructor/cohorts/{cohort.Id}/rubrics?lang=en");
        rubrics.Should().NotBeNull();
        rubrics!.Should().HaveCount(1);
        rubrics![0].Id.Should().Be(activeRubric.Id);
        rubrics[0].Criteria.Select(c => c.Id).Should().ContainInOrder(c1.Id, c2.Id);
        rubrics[0].Criteria[0].Name.Should().Be("Clarity");
        rubrics[0].Criteria[1].Name.Should().Be("فقط عربي");

        // 5. Owner instructor -> /students returns Active & Completed ordered by FullName
        var students = await _client.GetFromJsonAsync<List<CohortEvaluableStudentDto>>(
            $"/api/v1/instructor/cohorts/{cohort.Id}/students");
        students.Should().NotBeNull();
        students!.Select(s => s.StudentId).Should().ContainInOrder(completedSt.Id, activeSt.Id);
        students![0].FullName.Should().Be("Adam Completed");
        students[0].EnrollmentStatus.Should().Be(EnrollmentStatus.Completed);
        students[1].FullName.Should().Be("Zara Active");
        students[1].EnrollmentStatus.Should().Be(EnrollmentStatus.Active);

        // 6. Admin with cohorts.access.any bypass -> 200
        AuthorizeAs(
            Guid.NewGuid(),
            "admin@e.a",
            Roles.Admin,
            Permissions.EvaluationsManage,
            Permissions.CohortsAccessAny);
        (await _client.GetAsync($"/api/v1/instructor/cohorts/{cohort.Id}/students"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
