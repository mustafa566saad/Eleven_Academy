using Eleven.Application.Identity.Commands.Logout;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Identity;

public class LogoutCommandValidatorTests
{
    private readonly LogoutCommandValidator _validator = new();

    [Fact]
    public async Task Validate_WithNonEmptyToken_ShouldBeValid()
    {
        var command = new LogoutCommand("valid-token");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task Validate_WithEmptyToken_ShouldFail(string? token)
    {
        var command = new LogoutCommand(token!);
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "RefreshToken");
    }
}

