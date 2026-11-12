using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using FluentValidation;

namespace Eleven.Application.Sessions.Commands;

public record CreateSessionCommand(
    Guid CohortId,
    string Title,
    string? Description,
    SessionType Type,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? MeetingLink,
    string? Room,
    int? DisplayOrder) : ICommand<AdminSessionDto>;

public class CreateSessionCommandValidator : AbstractValidator<CreateSessionCommand>
{
    public CreateSessionCommandValidator()
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");

        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Session title is required.")
            .MaximumLength(200).WithMessage("Title cannot exceed 200 characters.");

        RuleFor(x => x.EndsAt)
            .GreaterThan(x => x.StartsAt).WithMessage("End time must be greater than start time.");

        RuleFor(x => x.DisplayOrder)
            .GreaterThanOrEqualTo(1)
            .When(x => x.DisplayOrder.HasValue)
            .WithMessage("Display order must be at least 1.");
    }
}

public class CreateSessionCommandHandler : ICommandHandler<CreateSessionCommand, AdminSessionDto>
{
    private readonly ISessionService _sessionService;

    public CreateSessionCommandHandler(ISessionService sessionService)
    {
        _sessionService = sessionService;
    }

    public async Task<Result<AdminSessionDto>> HandleAsync(CreateSessionCommand command, CancellationToken cancellationToken = default)
    {
        return await _sessionService.CreateAsync(
            command.CohortId,
            command.Title,
            command.Description,
            command.Type,
            command.StartsAt,
            command.EndsAt,
            command.MeetingLink,
            command.Room,
            command.DisplayOrder,
            cancellationToken);
    }
}
