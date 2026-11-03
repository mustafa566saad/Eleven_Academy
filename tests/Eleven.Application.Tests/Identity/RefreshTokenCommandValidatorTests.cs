using Eleven.Application.Identity.Commands.RefreshToken;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Identity;

public class RefreshTokenCommandValidatorTests
{
    private readonly RefreshTokenCommandValidator _validator = new();

    [Fact]
    public async Task Validate_WithNonEmptyToken_ShouldBeValid()
    {
        var command = new RefreshTokenCommand("valid-refresh-token");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task Validate_WithEmptyToken_ShouldFail(string? token)
    {
        var command = new RefreshTokenCommand(token!);
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "RefreshToken");
    }
}

