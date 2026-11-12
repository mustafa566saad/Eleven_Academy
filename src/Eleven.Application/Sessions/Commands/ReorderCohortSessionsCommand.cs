using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Sessions.Commands;

public record ReorderCohortSessionsCommand(
    Guid CohortId,
    IReadOnlyList<Guid> Ids) : ICommand<IReadOnlyList<AdminSessionDto>>;

public class ReorderCohortSessionsCommandValidator : AbstractValidator<ReorderCohortSessionsCommand>
{
    public ReorderCohortSessionsCommandValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");

        RuleFor(x => x.Ids)
            .NotEmpty().WithMessage("Reorder IDs cannot be empty.");
    }
}

public class ReorderCohortSessionsCommandHandler : ICommandHandler<ReorderCohortSessionsCommand, IReadOnlyList<AdminSessionDto>>
{
    private readonly ISessionService _sessionService;

    public ReorderCohortSessionsCommandHandler(ISessionService sessionService)
    {
        _sessionService = sessionService;
    }

    public async Task<Result<IReadOnlyList<AdminSessionDto>>> HandleAsync(
        ReorderCohortSessionsCommand command,
        CancellationToken cancellationToken = default)
    {
        return await _sessionService.ReorderCohortSessionsAsync(command.CohortId, command.Ids, cancellationToken);
    }
}
