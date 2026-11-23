using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Attendance.Update;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Attendance;

public sealed class AttendanceRecordUpdater(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService currentUserService,
    IOptions<AttendanceOptions> attendanceOptions) : IAttendanceRecordUpdater
{
    public async Task<Result<AttendanceRecordDto>> UpdateAsync(
        Guid recordId,
        UpdateAttendanceRequest request,
        UpdateMode mode,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validationFailures = ValidateRequest(request);
        if (validationFailures.Count > 0)
        {
            return Result.Failure<AttendanceRecordDto>(
                Error.Validation("Validation.Failed", string.Join("; ", validationFailures)));
        }

        var record = await dbContext.AttendanceRecords
            .Include(r => r.Session)
            .FirstOrDefaultAsync(r => r.Id == recordId, ct);

        if (record is null || record.Session is null)
        {
            return Result.Failure<AttendanceRecordDto>(
                Error.NotFound(
                    "Attendance.RecordNotFound",
                    $"Attendance record '{recordId}' was not found."));
        }

        if (mode == UpdateMode.Instructor)
        {
            var authResult = await ownershipService.EnsureCanManageCohortAsync(record.Session.CohortId, ct);
            if (!authResult.IsSuccess)
            {
                return Result.Failure<AttendanceRecordDto>(authResult.Error);
            }

            if (!currentUserService.HasPermission(Permissions.AttendanceOverride))
            {
                var editResult = AttendanceRules.CanInstructorEdit(
                    record.Session.StartsAt,
                    record.Session.EndsAt,
                    dateTimeProvider.UtcNowOffset,
                    attendanceOptions.Value.InstructorEditWindowDays);

                if (!editResult.IsSuccess)
                {
                    return Result.Failure<AttendanceRecordDto>(editResult.Error);
                }
            }
        }

        var targetStatus = request.Status ?? record.Status;
        var targetNotes = request.Notes is null
            ? record.Notes
            : (request.Notes.Length == 0 ? null : request.Notes);

        var statusChanged = targetStatus != record.Status;
        var notesChanged = !string.Equals(targetNotes, record.Notes, StringComparison.Ordinal);

        if (!statusChanged && !notesChanged)
        {
            return Result.Success(ToDto(record));
        }

        record.Status = targetStatus;
        record.Notes = targetNotes;
        record.UpdatedBy = currentUserService.UserId?.ToString() ?? "system";
        record.UpdatedAt = dateTimeProvider.UtcNowOffset;

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<AttendanceRecordDto>(
                Error.Conflict(
                    "Attendance.ConcurrentUpdate",
                    "The attendance record was modified concurrently. Please retry."));
        }

        return Result.Success(ToDto(record));
    }

    private static List<string> ValidateRequest(UpdateAttendanceRequest request)
    {
        var failures = new List<string>();

        if (!request.Status.HasValue && request.Notes is null)
        {
            failures.Add("Request: At least one of Status or Notes must be provided.");
        }

        if (request.Status.HasValue && !Enum.IsDefined(request.Status.Value))
        {
            failures.Add("Status: Invalid attendance status.");
        }

        var notesResult = AttendanceRules.ValidateNotes(request.Notes);
        if (!notesResult.IsSuccess)
        {
            failures.Add($"Notes: {notesResult.Error.Description}");
        }

        return failures;
    }

    private static AttendanceRecordDto ToDto(AttendanceRecord record) =>
        new(
            record.Id,
            record.SessionId,
            record.StudentId,
            record.Status,
            record.Notes,
            record.MarkedBy,
            record.MarkedAt,
            record.UpdatedBy,
            record.UpdatedAt);
}
