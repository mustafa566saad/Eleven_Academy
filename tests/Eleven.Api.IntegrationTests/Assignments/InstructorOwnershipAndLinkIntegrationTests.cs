using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Eleven.Api.IntegrationTests.Helpers;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Assignments;

[Collection("IntegrationTests")]
public class InstructorOwnershipAndLinkIntegrationTests(CustomWebApplicationFactory factory)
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

    private static void SetHttpContextUser(
        IServiceProvider sp,
        Guid? userId,
        string role = Roles.Instructor,
        params string[] permissions)
    {
        var accessor = sp.GetRequiredService<IHttpContextAccessor>();
        if (userId is null)
        {
            accessor.HttpContext = new DefaultHttpContext();
            return;
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.Value.ToString()),
            new(ClaimTypes.Role, role)
        };
        claims.AddRange(permissions.Select(p => new Claim("permission", p)));

        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"))
        };
    }

    private static async Task<Instructor> SeedUnlinkedInstructorAsync(
        ElevenDbContext db,
        bool isActive = true)
    {
        var instructor = new Instructor
        {
            Id = Guid.NewGuid(),
            UserId = null,
            IsActive = isActive,
            DisplayOrder = 1,
            Translations =
            [
                new InstructorTranslation { LanguageCode = "ar", Name = "مدرب", Bio = "نبذة" },
                new InstructorTranslation { LanguageCode = "en", Name = "Instructor", Bio = "Bio" }
            ]
        };
        db.Instructors.Add(instructor);
        await db.SaveChangesAsync();
        return instructor;
    }

    private static async Task<ApplicationUser> SeedUserWithRoleAsync(
        ElevenDbContext db,
        string roleName,
        bool isActive = true)
    {
        var email = $"{roleName.ToLowerInvariant()}_{Guid.NewGuid():N}@eleven.academy";
        var user = await EnrollmentTestData.SeedStudentUserAsync(db, email);
        if (!isActive)
        {
            user.IsActive = false;
            await db.SaveChangesAsync();
        }

        var role = await db.Roles.FirstAsync(r => r.Name == roleName);
        if (!await db.UserRoles.AnyAsync(ur => ur.UserId == user.Id && ur.RoleId == role.Id))
        {
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
            await db.SaveChangesAsync();
        }

        return user;
    }

    // ── Ownership tests ────────────────────────────────────────────────────────

    [Fact]
    public async Task IsInstructorOfCohort_AssignedToCohortsCourse_ReturnsTrue_AndEnsurePasses()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();
        var ownership = sp.GetRequiredService<IInstructorOwnershipService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"c_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COH_{Guid.NewGuid():N}");
        var (user, instructor) = await PortalTestData.CreateInstructorUserAsync(db);

        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1,
            IsPrimary = true
        });
        await db.SaveChangesAsync();

        var isInstructor = await ownership.IsInstructorOfCohortAsync(user.Id, cohort.Id);
        isInstructor.Should().BeTrue();

        SetHttpContextUser(sp, user.Id, Roles.Instructor);
        var ensureResult = await ownership.EnsureCanManageCohortAsync(cohort.Id);
        ensureResult.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task IsInstructorOfCohort_AssignedToAnotherCourse_ReturnsFalse_AndEnsureReturnsForbidden()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();
        var ownership = sp.GetRequiredService<IInstructorOwnershipService>();

        var courseA = await CatalogTestData.SeedCourseAsync(db, slug: $"ca_{Guid.NewGuid():N}");
        var courseB = await CatalogTestData.SeedCourseAsync(db, slug: $"cb_{Guid.NewGuid():N}");
        var cohortB = await CatalogTestData.SeedCohortAsync(db, courseB.Id, code: $"COHB_{Guid.NewGuid():N}");
        var (user, instructor) = await PortalTestData.CreateInstructorUserAsync(db);

        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = courseA.Id,
            InstructorId = instructor.Id,
            DisplayOrder = 1
        });
        await db.SaveChangesAsync();

        var isInstructor = await ownership.IsInstructorOfCohortAsync(user.Id, cohortB.Id);
        isInstructor.Should().BeFalse();

        SetHttpContextUser(sp, user.Id, Roles.Instructor);
        var ensureResult = await ownership.EnsureCanManageCohortAsync(cohortB.Id);
        ensureResult.IsFailure.Should().BeTrue();
        ensureResult.Error.Code.Should().Be("Access.NotCohortInstructor");
        ensureResult.Error.Type.Should().Be(ErrorType.Forbidden);
    }

    [Fact]
    public async Task IsInstructorOfCohort_UnlinkedUser_ReturnsFalse()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();
        var ownership = sp.GetRequiredService<IInstructorOwnershipService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"cu_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COHU_{Guid.NewGuid():N}");
        var unlinkedUser = await SeedUserWithRoleAsync(db, Roles.Instructor);

        var isInstructor = await ownership.IsInstructorOfCohortAsync(unlinkedUser.Id, cohort.Id);
        isInstructor.Should().BeFalse();

        SetHttpContextUser(sp, unlinkedUser.Id, Roles.Instructor);
        var ensureResult = await ownership.EnsureCanManageCohortAsync(cohort.Id);
        ensureResult.IsFailure.Should().BeTrue();
        ensureResult.Error.Code.Should().Be("Access.NotCohortInstructor");
    }

    [Fact]
    public async Task IsInstructorOfCohort_InactiveOrDeletedInstructor_ReturnsFalse()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();
        var ownership = sp.GetRequiredService<IInstructorOwnershipService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"cid_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COHID_{Guid.NewGuid():N}");

        // 1. Inactive instructor
        var (inactiveUser, inactiveInstructor) = await PortalTestData.CreateInstructorUserAsync(db);
        inactiveInstructor.IsActive = false;
        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = inactiveInstructor.Id,
            DisplayOrder = 1
        });
        await db.SaveChangesAsync();

        (await ownership.IsInstructorOfCohortAsync(inactiveUser.Id, cohort.Id)).Should().BeFalse();

        // 2. Soft-deleted instructor
        var (deletedUser, deletedInstructor) = await PortalTestData.CreateInstructorUserAsync(db);
        db.CourseInstructors.Add(new CourseInstructor
        {
            CourseId = course.Id,
            InstructorId = deletedInstructor.Id,
            DisplayOrder = 2
        });
        await db.SaveChangesAsync();

        deletedInstructor.IsDeleted = true;
        deletedInstructor.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        (await ownership.IsInstructorOfCohortAsync(deletedUser.Id, cohort.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task EnsureCanManageCohort_WithCohortsAccessAnyPermission_BypassesOwnership()
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ElevenDbContext>();
        var ownership = sp.GetRequiredService<IInstructorOwnershipService>();

        var course = await CatalogTestData.SeedCourseAsync(db, slug: $"cbyp_{Guid.NewGuid():N}");
        var cohort = await CatalogTestData.SeedCohortAsync(db, course.Id, code: $"COHBYP_{Guid.NewGuid():N}");

        // Admin user who is NOT an instructor at all, but has cohorts.access.any
        SetHttpContextUser(sp, Guid.NewGuid(), Roles.Admin, Permissions.CohortsAccessAny);
        var result = await ownership.EnsureCanManageCohortAsync(cohort.Id);
        result.IsSuccess.Should().BeTrue();
    }

    // ── Instructor-User Link HTTP endpoint tests ───────────────────────────────

    [Fact]
    public async Task LinkAndUnlinkUser_HappyPath_UpdatesAndClearsInstructorUserId()
    {
        Guid instructorId;
        Guid userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var instructor = await SeedUnlinkedInstructorAsync(db);
            var user = await SeedUserWithRoleAsync(db, Roles.Instructor);
            instructorId = instructor.Id;
            userId = user.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.InstructorsWrite));

        // 1. Link happy path -> 204
        var putResponse = await _client.PutAsJsonAsync(
            $"/api/v1/admin/instructors/{instructorId}/user",
            new LinkInstructorUserRequest(userId));
        putResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var updated = await db.Instructors.AsNoTracking().FirstAsync(i => i.Id == instructorId);
            updated.UserId.Should().Be(userId);
        }

        // 2. Unlink happy path -> 204
        var deleteResponse = await _client.DeleteAsync($"/api/v1/admin/instructors/{instructorId}/user");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var unlinked = await db.Instructors.AsNoTracking().FirstAsync(i => i.Id == instructorId);
            unlinked.UserId.Should().BeNull();
        }
    }

    [Fact]
    public async Task LinkUser_DuplicateUserOrInstructorAlreadyLinked_Returns409Conflict()
    {
        Guid instructor1Id;
        Guid instructor2Id;
        Guid user1Id;
        Guid user2Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var i1 = await SeedUnlinkedInstructorAsync(db);
            var i2 = await SeedUnlinkedInstructorAsync(db);
            var u1 = await SeedUserWithRoleAsync(db, Roles.Instructor);
            var u2 = await SeedUserWithRoleAsync(db, Roles.Instructor);

            instructor1Id = i1.Id;
            instructor2Id = i2.Id;
            user1Id = u1.Id;
            user2Id = u2.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.InstructorsWrite));

        // Link instructor1 <-> user1
        var first = await _client.PutAsJsonAsync(
            $"/api/v1/admin/instructors/{instructor1Id}/user",
            new LinkInstructorUserRequest(user1Id));
        first.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // One instructor per user: trying to link user1 to instructor2 -> 409
        var duplicateUser = await _client.PutAsJsonAsync(
            $"/api/v1/admin/instructors/{instructor2Id}/user",
            new LinkInstructorUserRequest(user1Id));
        duplicateUser.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // One user per instructor: trying to link user2 to instructor1 -> 409
        var duplicateInstructor = await _client.PutAsJsonAsync(
            $"/api/v1/admin/instructors/{instructor1Id}/user",
            new LinkInstructorUserRequest(user2Id));
        duplicateInstructor.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task LinkUser_UserWithoutInstructorRoleOrInactive_Returns400BadRequest()
    {
        Guid instructorId;
        Guid studentUserId;
        Guid inactiveInstructorUserId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var instructor = await SeedUnlinkedInstructorAsync(db);
            var studentUser = await SeedUserWithRoleAsync(db, Roles.Student);
            var inactiveUser = await SeedUserWithRoleAsync(db, Roles.Instructor, isActive: false);

            instructorId = instructor.Id;
            studentUserId = studentUser.Id;
            inactiveInstructorUserId = inactiveUser.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(Guid.NewGuid(), "admin@eleven.academy", Roles.Admin, Permissions.InstructorsWrite));

        var nonInstructorRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/instructors/{instructorId}/user",
            new LinkInstructorUserRequest(studentUserId));
        nonInstructorRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var inactiveRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/instructors/{instructorId}/user",
            new LinkInstructorUserRequest(inactiveInstructorUserId));
        inactiveRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LinkAndUnlinkUser_WithoutInstructorsWritePermission_Returns403Forbidden()
    {
        Guid instructorId;
        Guid userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
            var instructor = await SeedUnlinkedInstructorAsync(db);
            var user = await SeedUserWithRoleAsync(db, Roles.Instructor);
            instructorId = instructor.Id;
            userId = user.Id;
        }

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            BuildJwt(Guid.NewGuid(), "student@eleven.academy", Roles.Student));

        var putRes = await _client.PutAsJsonAsync(
            $"/api/v1/admin/instructors/{instructorId}/user",
            new LinkInstructorUserRequest(userId));
        putRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var delRes = await _client.DeleteAsync($"/api/v1/admin/instructors/{instructorId}/user");
        delRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
