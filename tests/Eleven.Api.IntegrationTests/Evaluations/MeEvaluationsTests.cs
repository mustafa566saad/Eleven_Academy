using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Evaluations.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Evaluations;

[Collection("IntegrationTests")]
public class MeEvaluationsTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly IConfiguration _config = factory.Services.GetRequiredService<IConfiguration>();

    private string BuildJwt(Guid userId, string email)
    {
        var jwt = _config.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Role, Roles.Student)
        };

        var token = new JwtSecurityToken(
            issuer: jwt["Issuer"],
            audience: jwt["Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [Fact]
    public async Task MeEvaluations_SerializationOmitsInternalFieldsAndIncludesComments()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        var (course, cohort, instUser, _, plan) =
            await EvaluationTestData.SeedCourseCohortInstructorAsync(db);
        var (st, _) = await EvaluationTestData.SeedEnrolledStudentAsync(
            db, cohort.Id, plan.Id, EnrollmentStatus.Active);
        var (rubric, criteria) = await EvaluationTestData.SeedRubricWithCriteriaAsync(db, course.Id, 1, 10m);

        var eval = await EvaluationTestData.SeedEvaluationAsync(
            db, cohort.Id, st.Id, rubric.Id, instUser.Id.ToString(),
            new DateOnly(2026, 6, 5), [(criteria[0].Id, 9m, "Nice")],
            comments: "Visible comment", isVisible: true);

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", BuildJwt(st.Id, st.Email!));

        var listRes = await _client.GetAsync("/api/v1/me/evaluations");
        listRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var listJson = await listRes.Content.ReadAsStringAsync();
        using (var doc = JsonDocument.Parse(listJson))
        {
            var item = doc.RootElement.GetProperty("items")[0];
            item.TryGetProperty("rowVersion", out _).Should().BeFalse();
            item.TryGetProperty("evaluatorUserId", out _).Should().BeFalse();
            item.GetProperty("comments").GetString().Should().Be("Visible comment");
        }

        var detailRes = await _client.GetAsync($"/api/v1/me/evaluations/{eval.Id}");
        detailRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var detailJson = await detailRes.Content.ReadAsStringAsync();
        using (var doc = JsonDocument.Parse(detailJson))
        {
            doc.RootElement.TryGetProperty("rowVersion", out _).Should().BeFalse();
            doc.RootElement.TryGetProperty("evaluatorUserId", out _).Should().BeFalse();
        }
    }
}
