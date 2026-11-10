using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Application.Courses.DTOs;
using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Courses;

public class CourseInstructorsIntegrationTests(CustomWebApplicationFactory factory)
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
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<Guid> CreateTestCourseAsync(string adminToken)
    {
        var createPayload = new CreateCourseRequest(
            Slug: $"course-{Guid.NewGuid():N}",
            IsPublished: true,
            DisplayOrder: 1,
            Translations:
            [
                new CourseTranslationDto("ar", "دورة الاختبار", "وصف تفصيلي لدورة الاختبار", "موجز", "مخرجات")
            ]);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/courses")
        {
            Content = JsonContent.Create(createPayload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<AdminCourseDto>();
        return created!.Id;
    }

    private async Task<Guid> CreateTestInstructorAsync(string adminToken, bool isActive = true, string name = "أستاذ تجريبي")
    {
        var payload = new CreateInstructorRequest(
            UserId: null,
            DisplayOrder: 1,
            IsActive: isActive,
            Translations:
            [
                new InstructorTranslationDto("ar", name, "سيرة ذاتية", "تخصص")
            ]);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/instructors")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<AdminInstructorDto>();
        return created!.Id;
    }

    private async Task DeleteTestInstructorAsync(string adminToken, Guid instructorId)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/instructors/{instructorId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        await _client.SendAsync(request);
    }

    [Fact]
    public async Task CourseInstructors_NonAdmin_ReturnsForbidden()
    {
        var studentToken = GenerateJwt(Roles.Student);
        var dummyCourseId = Guid.NewGuid();

        var getReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/courses/{dummyCourseId}/instructors");
        getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var getRes = await _client.SendAsync(getReq);
        getRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var putReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{dummyCourseId}/instructors")
        {
            Content = JsonContent.Create(Array.Empty<Guid>())
        };
        putReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var putRes = await _client.SendAsync(putReq);
        putRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CourseInstructors_AssignAndOrderPreserved_AndReplaceWorks()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CoursesRead,
            Permissions.CoursesWrite,
            Permissions.InstructorsRead,
            Permissions.InstructorsWrite,
            Permissions.InstructorsDelete
        ]);

        var courseId = await CreateTestCourseAsync(adminToken);
        var inst1 = await CreateTestInstructorAsync(adminToken, name: "المعلم الأول");
        var inst2 = await CreateTestInstructorAsync(adminToken, name: "المعلم الثاني");
        var inst3 = await CreateTestInstructorAsync(adminToken, name: "المعلم الثالث");

        try
        {
            // 1. Assign in specific order: [inst2, inst3, inst1]
            var orderedIds = new[] { inst2, inst3, inst1 };
            var putReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{courseId}/instructors")
            {
                Content = JsonContent.Create(orderedIds)
            };
            putReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var putRes = await _client.SendAsync(putReq);
            putRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var assigned = await putRes.Content.ReadFromJsonAsync<IReadOnlyList<CourseInstructorDto>>();
            assigned.Should().NotBeNull();
            assigned!.Should().HaveCount(3);

            assigned[0].InstructorId.Should().Be(inst2);
            assigned[0].DisplayOrder.Should().Be(1);
            assigned[0].IsPrimary.Should().BeTrue();

            assigned[1].InstructorId.Should().Be(inst3);
            assigned[1].DisplayOrder.Should().Be(2);
            assigned[1].IsPrimary.Should().BeFalse();

            assigned[2].InstructorId.Should().Be(inst1);
            assigned[2].DisplayOrder.Should().Be(3);
            assigned[2].IsPrimary.Should().BeFalse();

            // 2. GET returns the same order
            var getReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/courses/{courseId}/instructors");
            getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var getRes = await _client.SendAsync(getReq);
            getRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var retrieved = await getRes.Content.ReadFromJsonAsync<IReadOnlyList<CourseInstructorDto>>();
            retrieved.Should().NotBeNull();
            retrieved!.Select(ci => ci.InstructorId).Should().ContainInOrder(inst2, inst3, inst1);

            // 3. Replace with a single instructor: [inst1]
            var replaceReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{courseId}/instructors")
            {
                Content = JsonContent.Create(new[] { inst1 })
            };
            replaceReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var replaceRes = await _client.SendAsync(replaceReq);
            replaceRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var replaced = await replaceRes.Content.ReadFromJsonAsync<IReadOnlyList<CourseInstructorDto>>();
            replaced.Should().HaveCount(1);
            replaced![0].InstructorId.Should().Be(inst1);
            replaced[0].DisplayOrder.Should().Be(1);
            replaced[0].IsPrimary.Should().BeTrue();
        }
        finally
        {
            // Unassign all and delete test instructors
            var unassignReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{courseId}/instructors")
            {
                Content = JsonContent.Create(Array.Empty<Guid>())
            };
            unassignReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            await _client.SendAsync(unassignReq);

            await DeleteTestInstructorAsync(adminToken, inst1);
            await DeleteTestInstructorAsync(adminToken, inst2);
            await DeleteTestInstructorAsync(adminToken, inst3);
        }
    }

    [Fact]
    public async Task CourseInstructors_UnknownOrInactiveId_ReturnsBadRequest()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CoursesRead,
            Permissions.CoursesWrite,
            Permissions.InstructorsRead,
            Permissions.InstructorsWrite,
            Permissions.InstructorsDelete
        ]);

        var courseId = await CreateTestCourseAsync(adminToken);
        var activeInst = await CreateTestInstructorAsync(adminToken, isActive: true);
        var inactiveInst = await CreateTestInstructorAsync(adminToken, isActive: false);
        var unknownInstId = Guid.NewGuid();

        try
        {
            // Unknown ID
            var unknownReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{courseId}/instructors")
            {
                Content = JsonContent.Create(new[] { activeInst, unknownInstId })
            };
            unknownReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var unknownRes = await _client.SendAsync(unknownReq);
            unknownRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Inactive ID
            var inactiveReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{courseId}/instructors")
            {
                Content = JsonContent.Create(new[] { activeInst, inactiveInst })
            };
            inactiveReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var inactiveRes = await _client.SendAsync(inactiveReq);
            inactiveRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        finally
        {
            await DeleteTestInstructorAsync(adminToken, activeInst);
            await DeleteTestInstructorAsync(adminToken, inactiveInst);
        }
    }

    [Fact]
    public async Task CourseInstructors_InstructorDelete_BlockedWhileAssigned_AndAllowedAfterUnassign()
    {
        var adminToken = GenerateJwt(Roles.Admin,
        [
            Permissions.CoursesRead,
            Permissions.CoursesWrite,
            Permissions.InstructorsRead,
            Permissions.InstructorsWrite,
            Permissions.InstructorsDelete
        ]);

        var courseId = await CreateTestCourseAsync(adminToken);
        var instructorId = await CreateTestInstructorAsync(adminToken, name: "أستاذ محمي من الحذف");

        // 1. Assign instructor to course
        var assignReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{courseId}/instructors")
        {
            Content = JsonContent.Create(new[] { instructorId })
        };
        assignReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var assignRes = await _client.SendAsync(assignReq);
        assignRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Delete instructor while assigned -> 409 Conflict
        var deleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/instructors/{instructorId}");
        deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deleteRes = await _client.SendAsync(deleteReq);
        deleteRes.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var conflictProblem = await deleteRes.Content.ReadFromJsonAsync<ProblemDetails>();
        conflictProblem.Should().NotBeNull();
        conflictProblem!.Title.Should().Be("Instructor.AssignedToCourses");

        // 3. Unassign instructor by setting course instructors to empty array
        var unassignReq = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/admin/courses/{courseId}/instructors")
        {
            Content = JsonContent.Create(Array.Empty<Guid>())
        };
        unassignReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var unassignRes = await _client.SendAsync(unassignReq);
        unassignRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 4. Delete instructor after unassign -> 204 NoContent
        var deleteAllowedReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/admin/instructors/{instructorId}");
        deleteAllowedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deleteAllowedRes = await _client.SendAsync(deleteAllowedReq);
        deleteAllowedRes.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 5. Subsequent GET on instructor returns 404
        var verifyGetReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/instructors/{instructorId}");
        verifyGetReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var verifyGetRes = await _client.SendAsync(verifyGetReq);
        verifyGetRes.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
