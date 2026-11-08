using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Eleven.Api.Controllers;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Eleven.Api.IntegrationTests.Security;

public class PhaseDSecurityTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();

    // ------------------------------------------------------------------ S09
    [Fact]
    public void S09_EveryAdminController_HasClassLevelAuthorizeAttribute()
    {
        var apiAssembly = typeof(BaseApiController).Assembly;
        var adminControllers = apiAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.IsSubclassOf(typeof(BaseApiController)))
            .Where(t => t.Name.StartsWith("Admin", StringComparison.OrdinalIgnoreCase))
            .ToList();

        adminControllers.Should().NotBeEmpty("there must be Admin controllers in Eleven.Api");

        foreach (var controller in adminControllers)
        {
            var hasAuthorize = controller.GetCustomAttribute<AuthorizeAttribute>(inherit: true) != null;
            hasAuthorize.Should().BeTrue($"Controller '{controller.Name}' must have class-level [Authorize] attribute.");
        }
    }

    // ------------------------------------------------------------------ S11
    [Fact]
    public void S11_EveryHasPermissionValue_ExistsInPermissionsAll()
    {
        var apiAssembly = typeof(BaseApiController).Assembly;
        var permissionAttributes = apiAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.IsSubclassOf(typeof(ControllerBase)))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .SelectMany(m => m.GetCustomAttributes<HasPermissionAttribute>())
                .Concat(t.GetCustomAttributes<HasPermissionAttribute>()))
            .ToList();

        permissionAttributes.Should().NotBeEmpty("there should be actions protected by [HasPermission]");

        foreach (var attr in permissionAttributes)
        {
            Permissions.All.Should().Contain(attr.Policy,
                $"Permission '{attr.Policy}' used in [HasPermission] must be defined in Permissions.All.");
        }
    }

    // ------------------------------------------------------------------ S13
    [Fact]
    public async Task S13_SystemRole_PermissionEdit_IsRejected()
    {
        using var scope = _factory.Services.CreateScope();
        var adminRoleService = scope.ServiceProvider.GetRequiredService<IAdminRoleService>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var superAdminRole = await roleManager.FindByNameAsync(Roles.SuperAdmin);
        superAdminRole.Should().NotBeNull();
        superAdminRole!.IsSystem.Should().BeTrue();

        // Attempt to modify permissions of a system role
        var result = await adminRoleService.UpdateRoleAsync(
            superAdminRole.Id,
            description: "Modified Description",
            permissions: [Permissions.CoursesRead]); // modifying permissions

        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Roles.SystemRole");
        result.Error.Description.Should().Contain("System role permissions cannot be modified");
    }

    // ------------------------------------------------------------------ S05
    [Fact]
    public async Task S05_RefreshTokens_AreRevoked_AfterDeactivation()
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var adminUserService = scope.ServiceProvider.GetRequiredService<IAdminUserService>();

        // 1. Create a user
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"test_revoke_{Guid.NewGuid():N}@eleven.academy",
            Email = $"test_revoke_{Guid.NewGuid():N}@eleven.academy",
            FirstName = "Test",
            LastName = "User",
            EmailConfirmed = true,
            IsActive = true
        };
        await userManager.CreateAsync(user, "Password123!");

        // 2. Generate a token pair (which stores a refresh token)
        await tokenService.GenerateTokensAsync(user.Id, user.Email, [Roles.Student], []);

        var tokensBefore = await dbContext.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync();
        tokensBefore.Should().NotBeEmpty();

        // 3. Deactivate user
        var toggleResult = await adminUserService.ToggleUserStatusAsync(user.Id, false);
        toggleResult.IsSuccess.Should().BeTrue();

        // 4. Verify all active refresh tokens for user are revoked
        var tokensAfter = await dbContext.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync();
        tokensAfter.Should().BeEmpty("all refresh tokens must be revoked on deactivation");
    }

    [Fact]
    public async Task S05_DeactivatedUser_AccessTokenRejected_AfterCacheInvalidation()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var adminUserService = scope.ServiceProvider.GetRequiredService<IAdminUserService>();
        var memoryCache = scope.ServiceProvider.GetRequiredService<IMemoryCache>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        // 1. Create and authenticate active user
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"test_token_{Guid.NewGuid():N}@eleven.academy",
            Email = $"test_token_{Guid.NewGuid():N}@eleven.academy",
            FirstName = "Test",
            LastName = "Active",
            EmailConfirmed = true,
            IsActive = true
        };
        await userManager.CreateAsync(user, "Password123!");
        await userManager.AddToRoleAsync(user, Roles.Admin);

        var token = GenerateJwt(config, user.Id, user.Email!, Roles.Admin, [Permissions.GalleryManage]);

        // 2. Make authenticated request while user is active -> 200 OK
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/gallery");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var activeRes = await _client.SendAsync(req);
        activeRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Deactivate user (which also invalidates cache)
        await adminUserService.ToggleUserStatusAsync(user.Id, false);
        memoryCache.Remove($"user_active:{user.Id}");

        // 4. Request with same access token should now be rejected (401 Unauthorized)
        var req2 = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/gallery");
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var rejectedRes = await _client.SendAsync(req2);
        rejectedRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ------------------------------------------------------------------ S06 / S07
    [Fact]
    public async Task S06_S07_ResendConfirmation_ReturnsSameGenericResponse_AcrossAllCases()
    {
        using var scope = _factory.Services.CreateScope();
        var identityService = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        // Case A: Missing user
        var resMissing = await identityService.ResendConfirmationEmailAsync("missing_user_999@example.com");

        // Case B: Confirmed user
        var confirmedUser = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"confirmed_{Guid.NewGuid():N}@eleven.academy",
            Email = $"confirmed_{Guid.NewGuid():N}@eleven.academy",
            FirstName = "Confirmed",
            LastName = "User",
            EmailConfirmed = true,
            IsActive = true
        };
        await userManager.CreateAsync(confirmedUser, "Password123!");
        var resConfirmed = await identityService.ResendConfirmationEmailAsync(confirmedUser.Email!);

        // Case C: Unconfirmed active user
        var unconfirmedUser = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"unconfirmed_{Guid.NewGuid():N}@eleven.academy",
            Email = $"unconfirmed_{Guid.NewGuid():N}@eleven.academy",
            FirstName = "Unconfirmed",
            LastName = "User",
            EmailConfirmed = false,
            IsActive = true
        };
        await userManager.CreateAsync(unconfirmedUser, "Password123!");
        var resUnconfirmed = await identityService.ResendConfirmationEmailAsync(unconfirmedUser.Email!);

        // All three cases must return identical generic success message
        resMissing.IsSuccess.Should().BeTrue();
        resConfirmed.IsSuccess.Should().BeTrue();
        resUnconfirmed.IsSuccess.Should().BeTrue();

        resMissing.Value.Should().Be(resConfirmed.Value);
        resConfirmed.Value.Should().Be(resUnconfirmed.Value);
    }

    [Fact]
    public async Task S06_ResetPassword_MissingVsInactive_ReturnsIdenticalFailure()
    {
        using var scope = _factory.Services.CreateScope();
        var identityService = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        // Case A: Missing user
        var resMissing = await identityService.ResetPasswordAsync(
            "missing_reset_999@example.com", "anytoken", "NewPassword123!");

        // Case B: Inactive user
        var inactiveUser = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"inactive_{Guid.NewGuid():N}@eleven.academy",
            Email = $"inactive_{Guid.NewGuid():N}@eleven.academy",
            FirstName = "Inactive",
            LastName = "User",
            EmailConfirmed = true,
            IsActive = false
        };
        await userManager.CreateAsync(inactiveUser, "Password123!");
        var resInactive = await identityService.ResetPasswordAsync(
            inactiveUser.Email!, "anytoken", "NewPassword123!");

        // Both must return identical failure code and message
        resMissing.IsSuccess.Should().BeFalse();
        resInactive.IsSuccess.Should().BeFalse();

        resMissing.Error.Code.Should().Be(resInactive.Error.Code);
        resMissing.Error.Description.Should().Be(resInactive.Error.Description);
        resMissing.Error.Type.Should().Be(resInactive.Error.Type);
    }

    // ------------------------------------------------------------------ S10
    [Fact]
    public async Task S10_ConcurrentDeactivation_OfLastTwoSuperAdmins_LeavesAtLeastOneActive()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var dbContext = scope.ServiceProvider.GetRequiredService<ElevenDbContext>();

        // Ensure SuperAdmin role exists
        if (!await roleManager.RoleExistsAsync(Roles.SuperAdmin))
        {
            await roleManager.CreateAsync(new ApplicationRole { Name = Roles.SuperAdmin });
        }

        // Create two new SuperAdmin users
        var sa1 = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"sa1_{Guid.NewGuid():N}@eleven.academy",
            Email = $"sa1_{Guid.NewGuid():N}@eleven.academy",
            FirstName = "SA1",
            LastName = "Admin",
            EmailConfirmed = true,
            IsActive = true
        };
        var sa2 = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = $"sa2_{Guid.NewGuid():N}@eleven.academy",
            Email = $"sa2_{Guid.NewGuid():N}@eleven.academy",
            FirstName = "SA2",
            LastName = "Admin",
            EmailConfirmed = true,
            IsActive = true
        };

        await userManager.CreateAsync(sa1, "Password123!");
        await userManager.AddToRoleAsync(sa1, Roles.SuperAdmin);

        await userManager.CreateAsync(sa2, "Password123!");
        await userManager.AddToRoleAsync(sa2, Roles.SuperAdmin);

        // Deactivate all other super-admins to test the exact edge of two remaining
        var superAdminRole = await roleManager.FindByNameAsync(Roles.SuperAdmin);
        var otherSAs = await dbContext.UserRoles
            .Where(ur => ur.RoleId == superAdminRole!.Id && ur.UserId != sa1.Id && ur.UserId != sa2.Id)
            .Select(ur => ur.UserId)
            .ToListAsync();

        foreach (var uid in otherSAs)
        {
            var u = await userManager.FindByIdAsync(uid.ToString());
            if (u != null && u.IsActive)
            {
                u.IsActive = false;
                await userManager.UpdateAsync(u);
            }
        }

        // Run concurrent deactivation of sa1 and sa2 simultaneously
        using var scope1 = _factory.Services.CreateScope();
        using var scope2 = _factory.Services.CreateScope();
        var service1 = scope1.ServiceProvider.GetRequiredService<IAdminUserService>();
        var service2 = scope2.ServiceProvider.GetRequiredService<IAdminUserService>();

        var task1 = service1.ToggleUserStatusAsync(sa1.Id, false);
        var task2 = service2.ToggleUserStatusAsync(sa2.Id, false);

        var results = await Task.WhenAll(
            task1.ContinueWith(t => t.IsFaulted ? null : t.Result),
            task2.ContinueWith(t => t.IsFaulted ? null : t.Result));

        // Verify that NOT both succeeded: at most one succeeded, or exactly one
        var successCount = results.Count(r => r != null && r.IsSuccess);
        successCount.Should().BeLessThanOrEqualTo(1, "concurrent deactivation must never deactivate both super-admins");

        // Verify from database that at least one remains active
        var activeCount = await dbContext.UserRoles
            .Where(ur => ur.RoleId == superAdminRole!.Id)
            .Join(dbContext.Users, ur => ur.UserId, u => u.Id, (ur, u) => u)
            .CountAsync(u => u.IsActive && !u.IsDeleted);

        activeCount.Should().BeGreaterThanOrEqualTo(1, "there must always be at least one active SuperAdmin in the database");
    }

    private static string GenerateJwt(IConfiguration configuration, Guid userId, string email, string role, IEnumerable<string>? permissions = null)
    {
        var jwtSection = configuration.GetSection("Jwt");
        var secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Email, email),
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
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

