using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using FluentValidation;

namespace Eleven.Application.Courses.Commands;

public record DeleteCourseCommand(Guid Id) : ICommand<bool>;

public class DeleteCourseCommandValidator : AbstractValidator<DeleteCourseCommand>
{
    public DeleteCourseCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Course ID is required.");
    }
}

public class DeleteCourseCommandHandler : ICommandHandler<DeleteCourseCommand, bool>
{
    private readonly IEnumerable<IDeletionGuard<Course>> _guards;
    private readonly ICourseService _courseService;

    public DeleteCourseCommandHandler(
        IEnumerable<IDeletionGuard<Course>> guards,
        ICourseService courseService)
    {
        _guards = guards;
        _courseService = courseService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteCourseCommand command, CancellationToken cancellationToken = default)
    {
        // 1. Run all registered deletion guards and return the first failure
        foreach (var guard in _guards)
        {
            var guardResult = await guard.CanDeleteAsync(command.Id, cancellationToken);
            if (!guardResult.IsSuccess)
            {
                return Result<bool>.Failure(guardResult.Error);
            }
        }

        // 2. Perform soft deletion
        var deleteResult = await _courseService.DeleteAsync(command.Id, cancellationToken);
        if (!deleteResult.IsSuccess)
        {
            return Result<bool>.Failure(deleteResult.Error);
        }

        return Result.Success(true);
    }
}

