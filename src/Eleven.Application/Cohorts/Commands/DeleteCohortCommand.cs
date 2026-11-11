using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using FluentValidation;

namespace Eleven.Application.Cohorts.Commands;

public record DeleteCohortCommand(Guid Id) : ICommand<bool>;

public class DeleteCohortCommandValidator : AbstractValidator<DeleteCohortCommand>
{
    public DeleteCohortCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Cohort ID is required.");
    }
}

public class DeleteCohortCommandHandler : ICommandHandler<DeleteCohortCommand, bool>
{
    private readonly IEnumerable<IDeletionGuard<Cohort>> _guards;
    private readonly ICohortService _cohortService;

    public DeleteCohortCommandHandler(
        IEnumerable<IDeletionGuard<Cohort>> guards,
        ICohortService cohortService)
    {
        _guards = guards;
        _cohortService = cohortService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteCohortCommand command, CancellationToken cancellationToken = default)
    {
        foreach (var guard in _guards)
        {
            var guardResult = await guard.CanDeleteAsync(command.Id, cancellationToken);
            if (!guardResult.IsSuccess)
            {
                return Result<bool>.Failure(guardResult.Error);
            }
        }

        var deleteResult = await _cohortService.DeleteAsync(command.Id, cancellationToken);
        if (!deleteResult.IsSuccess)
        {
            return Result<bool>.Failure(deleteResult.Error);
        }

        return Result<bool>.Success(true);
    }
}
