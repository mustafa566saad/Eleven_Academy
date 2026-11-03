using Eleven.Domain.Common;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Common;

public class ResultTests
{
    [Fact]
    public void Success_ShouldCreateSuccessfulResult()
    {
        var result = Result.Success();

        result.IsSuccess.Should().BeTrue();
        result.IsFailure.Should().BeFalse();
        result.Error.Should().Be(Error.None);
    }

    [Fact]
    public void Failure_ShouldCreateFailedResultWithError()
    {
        var error = Error.Failure("Test.Error", "Test description");
        var result = Result.Failure(error);

        result.IsSuccess.Should().BeFalse();
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(error);
    }

    [Fact]
    public void TypedSuccess_ShouldContainValue()
    {
        var result = Result.Success("Hello World");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Hello World");
    }

    [Fact]
    public void TypedFailure_ShouldThrowWhenAccessingValue()
    {
        var error = Error.NotFound("Item.NotFound", "Item was not found");
        var result = Result.Failure<string>(error);

        result.IsSuccess.Should().BeFalse();
        result.Error.Type.Should().Be(ErrorType.NotFound);
        var act = () => result.Value;
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ImplicitOperator_FromValue_ShouldReturnSuccess()
    {
        Result<int> result = 42;

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(42);
    }

    [Fact]
    public void ImplicitOperator_FromError_ShouldReturnFailure()
    {
        var error = Error.Validation("User.InvalidEmail", "Email format is invalid");
        Result<int> result = error;

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Be(error);
    }
}

