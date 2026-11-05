using Eleven.Application.Admin.Users.Commands;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Admin;

public class CreateAdminUserCommandValidatorTests
{
    private readonly CreateAdminUserCommandValidator _validator = new();

    [Fact]
    public async Task Validate_WithValidData_ShouldBeValid()
    {
        var command = new CreateAdminUserCommand(
            "instructor@eleven.com",
            "Password123!",
            "Tarek",
            "Mohamed",
            "01098765432",
            ["Instructor"]);

        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Validate_WithEmptyRoles_ShouldFail()
    {
        var command = new CreateAdminUserCommand(
            "instructor@eleven.com",
            "Password123!",
            "Tarek",
            "Mohamed",
            "01098765432",
            []);

        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Roles");
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid-email")]
    public async Task Validate_WithInvalidEmail_ShouldFail(string email)
    {
        var command = new CreateAdminUserCommand(
            email,
            "Password123!",
            "Tarek",
            "Mohamed",
            "01098765432",
            ["Instructor"]);

        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Email");
    }
}

