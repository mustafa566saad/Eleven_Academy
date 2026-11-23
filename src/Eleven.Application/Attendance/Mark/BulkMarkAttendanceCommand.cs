using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Attendance.Mark;

public sealed record BulkMarkAttendanceCommand(
    Guid SessionId,
    IReadOnlyList<BulkAttendanceEntryRequest>? Entries) : ICommand<BulkMarkAttendanceResultDto>;

public sealed class BulkMarkAttendanceCommandValidator : AbstractValidator<BulkMarkAttendanceCommand>
{
    public const int MaxEntries = 500;

    public BulkMarkAttendanceCommandValidator()
    {
        RuleFor(x => x.SessionId)
            .NotEmpty().WithMessage("Session ID is required.");

        RuleFor(x => x.Entries)
            .NotNull().WithMessage("Entries collection is required.")
            .Must(e => e is null || e.Count <= MaxEntries)
            .WithMessage($"At most {MaxEntries} entries can be submitted in a single request.");

        RuleForEach(x => x.Entries).ChildRules(entry =>
        {
            entry.RuleFor(e => e.StudentId)
                .NotEmpty().WithMessage("Student ID is required.");

            entry.RuleFor(e => e.Status)
                .IsInEnum().WithMessage("Invalid attendance status.");

            entry.RuleFor(e => e.Notes)
                .Custom((notes, context) =>
                {
                    var result = AttendanceRules.ValidateNotes(notes);
                    if (!result.IsSuccess)
                    {
                        context.AddFailure(result.Error.Description);
                    }
                });
        });
    }
}

public sealed class BulkMarkAttendanceCommandHandler(IAttendanceMarkingService markingService)
    : ICommandHandler<BulkMarkAttendanceCommand, BulkMarkAttendanceResultDto>
{
    public Task<Result<BulkMarkAttendanceResultDto>> HandleAsync(
        BulkMarkAttendanceCommand command,
        CancellationToken cancellationToken = default)
    {
        return markingService.BulkMarkAsync(
            command.SessionId,
            command.Entries ?? [],
            cancellationToken);
    }
}
