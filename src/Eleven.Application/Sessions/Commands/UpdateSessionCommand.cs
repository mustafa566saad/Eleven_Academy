using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;
using FluentValidation;

namespace Eleven.Application.Sessions.Commands;

public record UpdateSessionCommand(
    Guid Id,
    string Title,
    string? Description,
    SessionType Type,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? MeetingLink,
    string? Room,
    int DisplayOrder) : ICommand<AdminSessionDto>;

public class UpdateSessionCommandValidator : AbstractValidator<UpdateSessionCommand>
{
    public UpdateSessionCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Session ID is required.");

        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Session title is required.")
            .MaximumLength(200).WithMessage("Title cannot exceed 200 characters.");

        RuleFor(x => x.EndsAt)
            .GreaterThan(x => x.StartsAt).WithMessage("End time must be greater than start time.");

        RuleFor(x => x.DisplayOrder)
            .GreaterThanOrEqualTo(1).WithMessage("Display order must be at least 1.");
    }
}

public class UpdateSessionCommandHandler : ICommandHandler<UpdateSessionCommand, AdminSessionDto>
{
    private readonly ISessionService _sessionService;

    public UpdateSessionCommandHandler(ISessionService sessionService)
    {
        _sessionService = sessionService;
    }

    public async Task<Result<AdminSessionDto>> HandleAsync(UpdateSessionCommand command, CancellationToken cancellationToken = default)
    {
        return await _sessionService.UpdateAsync(
            command.Id,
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
