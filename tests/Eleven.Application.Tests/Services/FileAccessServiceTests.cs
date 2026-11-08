using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Services;
using Eleven.Domain.Constants;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Eleven.Application.Tests.Services;

public class FileAccessServiceTests
{
    private readonly ICurrentUserService _anonymousUser = Substitute.For<ICurrentUserService>();
    private readonly ICurrentUserService _studentUser = Substitute.For<ICurrentUserService>();
    private readonly ICurrentUserService _adminUser = Substitute.For<ICurrentUserService>();

    public FileAccessServiceTests()
    {
        _anonymousUser.IsAuthenticated.Returns(false);

        _studentUser.IsAuthenticated.Returns(true);
        _studentUser.Roles.Returns([Roles.Student]);
        _studentUser.HasPermission(Arg.Any<string>()).Returns(false);

        _adminUser.IsAuthenticated.Returns(true);
        _adminUser.Roles.Returns([Roles.Admin]);
        _adminUser.HasPermission(Permissions.FilesReadAny).Returns(true);
    }

    [Fact]
    public async Task CanAccessAsync_PublicKey_AllowsAnonymousAccess()
    {
        var service = new FileAccessService([]);

        var decision = await service.CanAccessAsync("public/banners/banner1.png", _anonymousUser);

        decision.Should().Be(FileAccessDecision.Allowed);
    }

    [Fact]
    public async Task CanAccessAsync_PrivateKey_RequiresAuthentication_WhenAnonymous()
    {
        var service = new FileAccessService([]);

        var decision = await service.CanAccessAsync("materials/course1/lecture1.pdf", _anonymousUser);

        decision.Should().Be(FileAccessDecision.RequiresAuthentication);
    }

    [Fact]
    public async Task CanAccessAsync_PrivateKey_DeniesStudent_WhenNoRulesMatch()
    {
        var service = new FileAccessService([]);

        var decision = await service.CanAccessAsync("materials/course1/lecture1.pdf", _studentUser);

        decision.Should().Be(FileAccessDecision.Forbidden);
    }

    [Fact]
    public async Task CanAccessAsync_PrivateKey_AllowsUserWithFilesReadAnyPermission()
    {
        var service = new FileAccessService([]);

        var decision = await service.CanAccessAsync("materials/course1/lecture1.pdf", _adminUser);

        decision.Should().Be(FileAccessDecision.Allowed);
    }

    [Fact]
    public async Task CanAccessAsync_PrivateKey_AllowsSuperAdminRole()
    {
        var superAdmin = Substitute.For<ICurrentUserService>();
        superAdmin.IsAuthenticated.Returns(true);
        superAdmin.Roles.Returns([Roles.SuperAdmin]);

        var service = new FileAccessService([]);

        var decision = await service.CanAccessAsync("confidential/contract.pdf", superAdmin);

        decision.Should().Be(FileAccessDecision.Allowed);
    }

    [Fact]
    public async Task CanAccessAsync_CustomRule_GrantsAccessToMatchingKey()
    {
        // Custom rule added by a future milestone (e.g. course material rule)
        var customRule = Substitute.For<IFileAccessRule>();
        customRule.AppliesTo("courses/material.pdf").Returns(true);
        customRule.CanAccessAsync("courses/material.pdf", _studentUser).Returns(Task.FromResult(true));

        var service = new FileAccessService([customRule]);

        var decision = await service.CanAccessAsync("courses/material.pdf", _studentUser);

        decision.Should().Be(FileAccessDecision.Allowed);
    }

    [Fact]
    public async Task CanAccessAsync_CustomRule_WhenEvaluationFails_ReturnsForbidden()
    {
        var customRule = Substitute.For<IFileAccessRule>();
        customRule.AppliesTo("courses/unauthorized.pdf").Returns(true);
        customRule.CanAccessAsync("courses/unauthorized.pdf", _studentUser).Returns(Task.FromResult(false));

        var service = new FileAccessService([customRule]);

        var decision = await service.CanAccessAsync("courses/unauthorized.pdf", _studentUser);

        decision.Should().Be(FileAccessDecision.Forbidden);
    }

    [Theory]
    [InlineData("PUBLIC/banners/banner1.png")]
    [InlineData("Public/banners/banner1.png")]
    public async Task CanAccessAsync_UppercasePublicKey_RequiresAuthentication_WhenAnonymous(string uppercaseKey)
    {
        var service = new FileAccessService([]);

        var decision = await service.CanAccessAsync(uppercaseKey, _anonymousUser);

        decision.Should().Be(FileAccessDecision.RequiresAuthentication);
    }
}

