using Eleven.Application.Common.Interfaces;
using Eleven.Application.Identity.Commands.GoogleLogin;
using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Eleven.Application.Tests.Identity;

public class GoogleLoginCommandTests
{
    private readonly GoogleLoginCommandValidator _validator = new();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validator_WhenIdTokenIsEmpty_FailsValidation(string idToken)
    {
        var result = _validator.Validate(new GoogleLoginCommand(idToken));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(GoogleLoginCommand.IdToken));
    }

    [Fact]
    public void Validator_WhenIdTokenIsProvided_PassesValidation()
    {
        var result = _validator.Validate(new GoogleLoginCommand("valid-id-token"));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Handler_DelegatesToIdentityService()
    {
        var identityService = Substitute.For<IIdentityService>();
        var expected = Result<AuthResponseDto>.Success(new AuthResponseDto(
            "access-token",
            "refresh-token",
            DateTimeOffset.UtcNow.AddMinutes(15),
            new UserDto(Guid.NewGuid(), "student@gmail.com", "Ali", "Hassan", null, "ar", "Africa/Cairo", ["Student"], [])));

        identityService.GoogleLoginAsync("google-token", "127.0.0.1", Arg.Any<CancellationToken>())
            .Returns(expected);

        var handler = new GoogleLoginCommandHandler(identityService);
        var result = await handler.HandleAsync(new GoogleLoginCommand("google-token", "127.0.0.1"));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(expected.Value);
    }
}
