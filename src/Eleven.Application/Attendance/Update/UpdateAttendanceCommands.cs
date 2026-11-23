using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Attendance.Update;

public sealed record InstructorUpdateAttendanceCommand(
    Guid RecordId,
    AttendanceStatus? Status,
    string? Notes) : ICommand<AttendanceRecordDto>;

public sealed record AdminUpdateAttendanceCommand(
    Guid RecordId,
    AttendanceStatus? Status,
    string? Notes) : ICommand<AttendanceRecordDto>;

internal static class AttendanceUpdateValidatorRules
{
    public static void Apply<T>(
        AbstractValidator<T> validator,
        Func<T, Guid> getRecordId,
        Func<T, AttendanceStatus?> getStatus,
        Func<T, string?> getNotes)
    {
        validator.RuleFor(x => getRecordId(x))
            .NotEmpty()
            .WithName("RecordId")
            .WithMessage("Record ID is required.");

        validator.RuleFor(x => x)
            .Must(x => getStatus(x).HasValue || getNotes(x) is not null)
            .WithName("Request")
            .WithMessage("At least one of Status or Notes must be provided.");

        validator.RuleFor(x => getStatus(x))
            .Must(s => !s.HasValue || Enum.IsDefined(s.Value))
            .WithName("Status")
            .WithMessage("Invalid attendance status.");

        validator.RuleFor(x => getNotes(x))
            .Custom((notes, context) =>
            {
                var result = AttendanceRules.ValidateNotes(notes);
                if (!result.IsSuccess)
                {
                    context.AddFailure("Notes", result.Error.Description);
                }
            });
    }
}

public sealed class InstructorUpdateAttendanceCommandValidator : AbstractValidator<InstructorUpdateAttendanceCommand>
{
    public InstructorUpdateAttendanceCommandValidator()
    {
        AttendanceUpdateValidatorRules.Apply(this, x => x.RecordId, x => x.Status, x => x.Notes);
    }
}

public sealed class AdminUpdateAttendanceCommandValidator : AbstractValidator<AdminUpdateAttendanceCommand>
{
    public AdminUpdateAttendanceCommandValidator()
    {
        AttendanceUpdateValidatorRules.Apply(this, x => x.RecordId, x => x.Status, x => x.Notes);
    }
}

public sealed class InstructorUpdateAttendanceCommandHandler(IAttendanceRecordUpdater updater)
    : ICommandHandler<InstructorUpdateAttendanceCommand, AttendanceRecordDto>
{
    public Task<Result<AttendanceRecordDto>> HandleAsync(
        InstructorUpdateAttendanceCommand command,
        CancellationToken cancellationToken = default)
    {
        return updater.UpdateAsync(
            command.RecordId,
            new UpdateAttendanceRequest(command.Status, command.Notes),
            UpdateMode.Instructor,
            cancellationToken);
    }
}

public sealed class AdminUpdateAttendanceCommandHandler(IAttendanceRecordUpdater updater)
    : ICommandHandler<AdminUpdateAttendanceCommand, AttendanceRecordDto>
{
    public Task<Result<AttendanceRecordDto>> HandleAsync(
        AdminUpdateAttendanceCommand command,
        CancellationToken cancellationToken = default)
    {
        return updater.UpdateAsync(
            command.RecordId,
            new UpdateAttendanceRequest(command.Status, command.Notes),
            UpdateMode.Admin,
            cancellationToken);
    }
}
