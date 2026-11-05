using Eleven.Application.Admin.Roles.Commands;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Admin;

public class CreateRoleCommandValidatorTests
{
    private readonly CreateRoleCommandValidator _validator = new();

    [Fact]
    public async Task Validate_WithValidData_ShouldBeValid()
    {
        var command = new CreateRoleCommand(
            "Accountant",
            "Handles student payments and financial refunds",
            ["payments.read", "payments.write"]);

        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Validate_WithEmptyName_ShouldFail(string name)
    {
        var command = new CreateRoleCommand(
            name,
            "Description",
            ["payments.read"]);

        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Name");
    }

    [Fact]
    public async Task Validate_WithNullPermissions_ShouldFail()
    {
        var command = new CreateRoleCommand(
            "Manager",
            "Description",
            null!);

        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Permissions");
    }
}

