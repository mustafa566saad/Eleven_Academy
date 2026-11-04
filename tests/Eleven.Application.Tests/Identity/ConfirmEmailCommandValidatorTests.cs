using Eleven.Application.Identity.Commands.ConfirmEmail;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Identity;

public class ConfirmEmailCommandValidatorTests
{
    private readonly ConfirmEmailCommandValidator _validator = new();

    [Fact]
    public async Task Validate_WithValidParameters_ShouldBeValid()
    {
        var command = new ConfirmEmailCommand(Guid.NewGuid(), "valid-token-string");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Validate_WithEmptyUserId_ShouldFail()
    {
        var command = new ConfirmEmailCommand(Guid.Empty, "valid-token-string");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "UserId");
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task Validate_WithEmptyToken_ShouldFail(string? token)
    {
        var command = new ConfirmEmailCommand(Guid.NewGuid(), token!);
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Token");
    }
}

