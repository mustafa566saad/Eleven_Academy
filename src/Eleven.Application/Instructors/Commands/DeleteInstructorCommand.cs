using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using FluentValidation;

namespace Eleven.Application.Instructors.Commands;

public record DeleteInstructorCommand(Guid Id) : ICommand<bool>;

public class DeleteInstructorCommandValidator : AbstractValidator<DeleteInstructorCommand>
{
    public DeleteInstructorCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Instructor ID is required.");
    }
}

public class DeleteInstructorCommandHandler : ICommandHandler<DeleteInstructorCommand, bool>
{
    private readonly IEnumerable<IDeletionGuard<Instructor>> _guards;
    private readonly IInstructorService _instructorService;

    public DeleteInstructorCommandHandler(
        IEnumerable<IDeletionGuard<Instructor>> guards,
        IInstructorService instructorService)
    {
        _guards = guards;
        _instructorService = instructorService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteInstructorCommand command, CancellationToken cancellationToken = default)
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
        var deleteResult = await _instructorService.DeleteAsync(command.Id, cancellationToken);
        if (!deleteResult.IsSuccess)
        {
            return Result<bool>.Failure(deleteResult.Error);
        }

        return Result<bool>.Success(true);
    }
}
