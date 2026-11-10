using Eleven.Application.Common.Interfaces;
using Eleven.Application.Instructors.Commands;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using FluentAssertions;
using NSubstitute;

namespace Eleven.Application.Tests.Instructors;

public class DeleteInstructorCommandHandlerTests
{
    private readonly IInstructorService _instructorService = Substitute.For<IInstructorService>();

    [Fact]
    public async Task HandleAsync_WhenGuardFails_ReturnsGuardErrorAndBlocksDelete()
    {
        // Arrange
        var instructorId = Guid.NewGuid();
        var guard = Substitute.For<IDeletionGuard<Instructor>>();
        var blockingError = Error.Conflict("Instructor.HasCourses", "Cannot delete instructor with active courses.");

        guard.CanDeleteAsync(instructorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Failure(blockingError)));

        var handler = new DeleteInstructorCommandHandler([guard], _instructorService);
        var command = new DeleteInstructorCommand(instructorId);

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(blockingError);
        await _instructorService.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenMultipleGuardsAndFirstFails_ReturnsFirstGuardError()
    {
        // Arrange
        var instructorId = Guid.NewGuid();
        var guard1 = Substitute.For<IDeletionGuard<Instructor>>();
        var guard2 = Substitute.For<IDeletionGuard<Instructor>>();

        var error1 = Error.Conflict("Instructor.HasCourses", "Instructor has courses.");
        var error2 = Error.Conflict("Instructor.HasCohorts", "Instructor has cohorts.");

        guard1.CanDeleteAsync(instructorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Failure(error1)));
        guard2.CanDeleteAsync(instructorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Failure(error2)));

        var handler = new DeleteInstructorCommandHandler([guard1, guard2], _instructorService);
        var command = new DeleteInstructorCommand(instructorId);

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(error1);
        await guard2.DidNotReceive().CanDeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _instructorService.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenAllGuardsSucceed_CallsInstructorServiceDelete()
    {
        // Arrange
        var instructorId = Guid.NewGuid();
        var guard1 = Substitute.For<IDeletionGuard<Instructor>>();
        var guard2 = Substitute.For<IDeletionGuard<Instructor>>();

        guard1.CanDeleteAsync(instructorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success()));
        guard2.CanDeleteAsync(instructorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success()));

        _instructorService.DeleteAsync(instructorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success()));

        var handler = new DeleteInstructorCommandHandler([guard1, guard2], _instructorService);
        var command = new DeleteInstructorCommand(instructorId);

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _instructorService.Received(1).DeleteAsync(instructorId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenNoGuardsRegistered_CallsInstructorServiceDelete()
    {
        // Arrange
        var instructorId = Guid.NewGuid();
        _instructorService.DeleteAsync(instructorId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success()));

        var handler = new DeleteInstructorCommandHandler([], _instructorService);
        var command = new DeleteInstructorCommand(instructorId);

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _instructorService.Received(1).DeleteAsync(instructorId, Arg.Any<CancellationToken>());
    }
}
