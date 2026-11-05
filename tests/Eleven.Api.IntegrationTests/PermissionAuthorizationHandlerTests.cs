using System.Security.Claims;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace Eleven.Api.IntegrationTests;

public class PermissionAuthorizationHandlerTests
{
    private readonly PermissionAuthorizationHandler _handler = new();

    [Fact]
    public async Task HandleRequirement_WithSuperAdminRole_ShouldSucceedWithoutPermissionClaim()
    {
        var requirement = new PermissionAuthorizationRequirement("users.delete");
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, Roles.SuperAdmin)],
            "TestAuth"));

        var context = new AuthorizationHandlerContext([requirement], user, null);

        await _handler.HandleAsync(context);

        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirement_WithMatchingPermissionClaim_ShouldSucceed()
    {
        var requirement = new PermissionAuthorizationRequirement("courses.read");
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Role, Roles.Instructor),
                new Claim("permission", "courses.read")
            ],
            "TestAuth"));

        var context = new AuthorizationHandlerContext([requirement], user, null);

        await _handler.HandleAsync(context);

        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleRequirement_WithoutPermissionClaim_ShouldNotSucceed()
    {
        var requirement = new PermissionAuthorizationRequirement("roles.manage");
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Role, Roles.Student),
                new Claim("permission", "courses.read")
            ],
            "TestAuth"));

        var context = new AuthorizationHandlerContext([requirement], user, null);

        await _handler.HandleAsync(context);

        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleRequirement_Unauthenticated_ShouldNotSucceed()
    {
        var requirement = new PermissionAuthorizationRequirement("users.read");
        var user = new ClaimsPrincipal(new ClaimsIdentity());

        var context = new AuthorizationHandlerContext([requirement], user, null);

        await _handler.HandleAsync(context);

        context.HasSucceeded.Should().BeFalse();
    }
}

