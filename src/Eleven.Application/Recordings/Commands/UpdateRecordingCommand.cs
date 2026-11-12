using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Recordings.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Recordings.Commands;

public record UpdateRecordingCommand(
    Guid Id,
    string? Url,
    string? StorageKey,
    int? DurationSeconds) : ICommand<AdminRecordingDto>;

public class UpdateRecordingCommandValidator : AbstractValidator<UpdateRecordingCommand>
{
    public UpdateRecordingCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Recording ID is required.");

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

public class UpdateRecordingCommandHandler : ICommandHandler<UpdateRecordingCommand, AdminRecordingDto>
{
    private readonly IRecordingService _recordingService;

    public UpdateRecordingCommandHandler(IRecordingService recordingService)
    {
        _recordingService = recordingService;
    }

    public async Task<Result<AdminRecordingDto>> HandleAsync(
        UpdateRecordingCommand command,
        CancellationToken cancellationToken = default)
    {
        return await _recordingService.UpdateAsync(
            command.Id,
            command.Url,
            command.StorageKey,
            command.DurationSeconds,
            cancellationToken);
    }
}
