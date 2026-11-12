using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Recordings.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Recordings.Commands;

public record CreateRecordingCommand(
    Guid SessionId,
    string? Url,
    string? StorageKey,
    int? DurationSeconds) : ICommand<AdminRecordingDto>;

public class CreateRecordingCommandValidator : AbstractValidator<CreateRecordingCommand>
{
    public CreateRecordingCommandValidator()
    {
        RuleFor(x => x.SessionId)
            .NotEmpty().WithMessage("Session ID is required.");

        RuleFor(x => x)
            .Must(x => !(!string.IsNullOrWhiteSpace(x.Url) && !string.IsNullOrWhiteSpace(x.StorageKey)))
            .WithMessage("Cannot specify both Url and StorageKey.")
            .Must(x => !string.IsNullOrWhiteSpace(x.Url) || !string.IsNullOrWhiteSpace(x.StorageKey))
            .WithMessage("Either Url or StorageKey must be provided.");

        When(x => !string.IsNullOrWhiteSpace(x.Url), () =>
        {
            RuleFor(x => x.Url)
                .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                .WithMessage("Url must be a valid absolute HTTPS URL.");
        });

        When(x => !string.IsNullOrWhiteSpace(x.StorageKey), () =>
        {
            RuleFor(x => x.StorageKey)
                .Must(k => !k!.Contains(".."))
                .WithMessage("Path traversal is not allowed in storage keys.")
                .Must(k => !k!.Trim().StartsWith('/'))
                .WithMessage("Storage key cannot start with a slash.")
                .Must(k => !k!.Contains('\\'))
                .WithMessage("Storage key cannot contain backslashes.")
                .Must(k => !k!.Trim().StartsWith("public/", StringComparison.OrdinalIgnoreCase))
                .WithMessage("Recordings must be private and cannot use a public storage key.");
        });

        When(x => x.DurationSeconds.HasValue, () =>
        {
            RuleFor(x => x.DurationSeconds!.Value)
                .GreaterThanOrEqualTo(0)
                .WithMessage("Duration cannot be negative.");
        });
    }
}

public class CreateRecordingCommandHandler : ICommandHandler<CreateRecordingCommand, AdminRecordingDto>
{
    private readonly IRecordingService _recordingService;

    public CreateRecordingCommandHandler(IRecordingService recordingService)
    {
        _recordingService = recordingService;
    }

    public async Task<Result<AdminRecordingDto>> HandleAsync(
        CreateRecordingCommand command,
        CancellationToken cancellationToken = default)
    {
        return await _recordingService.CreateAsync(
            command.SessionId,
            command.Url,
            command.StorageKey,
            command.DurationSeconds,
            cancellationToken);
    }
}
