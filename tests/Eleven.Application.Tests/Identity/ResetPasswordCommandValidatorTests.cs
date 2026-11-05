using Eleven.Application.Identity.Commands.ResetPassword;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Identity;

public class ResetPasswordCommandValidatorTests
{
    private readonly ResetPasswordCommandValidator _validator = new();

    [Fact]
    public async Task Validate_WithValidData_ShouldBeValid()
    {
        var command = new ResetPasswordCommand("student@eleven.com", "valid-token", "NewPass123", "NewPass123");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task Validate_WithInvalidEmail_ShouldFail(string email)
    {
        var command = new ResetPasswordCommand(email, "valid-token", "NewPass123", "NewPass123");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Email");
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task Validate_WithEmptyToken_ShouldFail(string? token)
    {
        var command = new ResetPasswordCommand("student@eleven.com", token!, "NewPass123", "NewPass123");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Token");
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("alllowercase1")]
    [InlineData("ALLUPPERCASE1")]
    [InlineData("NoDigitsHere!")]
    public async Task Validate_WithWeakPassword_ShouldFail(string password)
    {
        var command = new ResetPasswordCommand("student@eleven.com", "valid-token", password, password);
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "NewPassword");
    }

    [Fact]
    public async Task Validate_WithMismatchedPasswords_ShouldFail()
    {
        var command = new ResetPasswordCommand("student@eleven.com", "valid-token", "NewPass123", "DifferentPass123");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "ConfirmPassword");
    }
}

