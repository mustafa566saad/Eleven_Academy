using Eleven.Application.Identity.Commands.Register;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Identity;

public class RegisterCommandValidatorTests
{
    private readonly RegisterCommandValidator _validator = new();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Validate_RequiresAddress(string? address)
    {
        var command = new RegisterCommand("student@eleven.com", "Password123", "Ahmed", "Ali", address!, "01012345678");
        _validator.Validate(command).Errors.Should().Contain(e => e.PropertyName == "Address");
    }

    [Fact]
    public void Validate_RejectsLongAddress()
    {
        var command = new RegisterCommand("student@eleven.com", "Password123", "Ahmed", "Ali", new string('a', 301), "01012345678");
        _validator.Validate(command).Errors.Should().Contain(e => e.PropertyName == "Address");
    }

    [Fact]
    public async Task Validate_WithValidData_ShouldBeValid()
    {
        var command = new RegisterCommand("student@eleven.com", "Password123", "Ahmed", "Ali", "Gleem", "01012345678");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123456")]
    [InlineData("01012345678abc")]
    [InlineData("1234567890123456")]
    public void Validate_RejectsMissingOrInvalidPhone(string? phone)
    {
        var command = new RegisterCommand("student@eleven.com", "Password123", "Ahmed", "Ali", "Gleem", phone!);
        _validator.Validate(command).Errors.Should().Contain(e => e.PropertyName == "Phone");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task Validate_WithInvalidEmail_ShouldFail(string email)
    {
        var command = new RegisterCommand(email, "Password123", "Ahmed", "Ali", "Gleem", "01012345678");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Email");
    }

    [Theory]
    [InlineData("")] // empty
    [InlineData("short")] // < 8
    [InlineData("alllowercase1")] // no uppercase
    [InlineData("ALLUPPERCASE1")] // no lowercase
    [InlineData("NoDigitsHere!")] // no digit
    public async Task Validate_WithWeakPassword_ShouldFail(string password)
    {
        var command = new RegisterCommand("student@eleven.com", password, "Ahmed", "Ali", "Gleem", "01012345678");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Password");
    }

    [Theory]
    [InlineData("", "Ali")]
    [InlineData("Ahmed", "")]
    public async Task Validate_WithEmptyNames_ShouldFail(string firstName, string lastName)
    {
        var command = new RegisterCommand("student@eleven.com", "Password123", firstName, lastName, "Gleem", "01012345678");
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Validate_WithPhoneExceedingMaxLength_ShouldFail()
    {
        var longPhone = new string('1', 51);
        var command = new RegisterCommand("student@eleven.com", "Password123", "Ahmed", "Ali", "Gleem", longPhone);
        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Phone");
    }
}
