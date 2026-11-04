using Eleven.Application.Identity.Commands.ResendConfirmation;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Identity;

public class ResendConfirmationCommandValidatorTests
{
    private readonly ResendConfirmationCommandValidator _validator = new();

    [Fact]
    public async Task Validate_WithValidEmail_ShouldBeValid()
    {
        var command = new ResendConfirmationCommand("student@eleven.com");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task Validate_WithInvalidEmail_ShouldFail(string email)
    {
        var command = new ResendConfirmationCommand(email);
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Email");
    }
}

