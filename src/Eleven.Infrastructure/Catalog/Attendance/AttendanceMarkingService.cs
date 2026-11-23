using Eleven.Application.Attendance.DTOs;
using Eleven.Application.Attendance.Mark;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Domain.Attendance;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Attendance;

public sealed class AttendanceMarkingService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    IAttendanceRosterService rosterService,
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService currentUserService,
    IOptions<AttendanceOptions> attendanceOptions) : IAttendanceMarkingService
{
    public async Task<Result<BulkMarkAttendanceResultDto>> BulkMarkAsync(
        Guid sessionId,
        IReadOnlyList<BulkAttendanceEntryRequest> entries,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (entries.Count > BulkMarkAttendanceCommandValidator.MaxEntries)
        {
            return Result.Failure<BulkMarkAttendanceResultDto>(
                Error.Validation(
                    "Validation.Failed",
                    $"entries: At most {BulkMarkAttendanceCommandValidator.MaxEntries} entries can be submitted in a single request."));
        }

        // 1. Session exists and is trackable
        var session = await dbContext.Sessions
            .AsNoTracking()
            .Where(s => s.Id == sessionId)
            .Select(s => new { s.Id, s.CohortId, s.Type, s.StartsAt, s.EndsAt })
            .FirstOrDefaultAsync(ct);

        if (session is null)
        {
            return Result.Failure<BulkMarkAttendanceResultDto>(
                Error.NotFound("Session.NotFound", $"Session '{sessionId}' was not found."));
        }

        if (!AttendanceRules.IsTrackable(session.Type, session.StartsAt))
        {
            return Result.Failure<BulkMarkAttendanceResultDto>(
                Error.Conflict(
                    "Attendance.SessionNotTrackable",
                    "Attendance is not tracked for this session type."));
        }

        // 2. Ownership
        var authResult = await ownershipService.EnsureCanManageCohortAsync(session.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<BulkMarkAttendanceResultDto>(authResult.Error);
        }

        // 3. Session must have started
        var now = dateTimeProvider.UtcNowOffset;
        var canMarkResult = AttendanceRules.CanMark(session.StartsAt, now);
        if (!canMarkResult.IsSuccess)
        {
            return Result.Failure<BulkMarkAttendanceResultDto>(canMarkResult.Error);
        }

        // 4. Edit window unless caller has attendance.override
        if (!currentUserService.HasPermission(Permissions.AttendanceOverride))
        {
            var editResult = AttendanceRules.CanInstructorEdit(
                session.StartsAt,
                session.EndsAt,
                now,
                attendanceOptions.Value.InstructorEditWindowDays);

            if (!editResult.IsSuccess)
            {
                return Result.Failure<BulkMarkAttendanceResultDto>(editResult.Error);
            }
        }

        // 5. Roster check: Unknown / Duplicates are validation errors on entries[i].studentId
        var rosterIds = await rosterService.GetRosterIdsAsync(session.CohortId, ct);
        var submittedIds = entries.Select(e => e.StudentId).ToList();
        var check = RosterRules.Check(rosterIds, submittedIds);

        if (check.Unknown.Count > 0 || check.Duplicates.Count > 0)
        {
            var unknownSet = new HashSet<Guid>(check.Unknown);
            var seen = new HashSet<Guid>();
            var failures = new List<string>();

            for (var i = 0; i < entries.Count; i++)
            {
                var studentId = entries[i].StudentId;
                if (unknownSet.Contains(studentId))
                {
                    failures.Add($"entries[{i}].studentId: Student '{studentId}' is not actively enrolled in this cohort.");
                }

                if (!seen.Add(studentId))
                {
                    failures.Add($"entries[{i}].studentId: Duplicate student ID '{studentId}' in entries.");
                }
            }

            return Result.Failure<BulkMarkAttendanceResultDto>(
                Error.Validation("Validation.Failed", string.Join("; ", failures)));
        }

        // 6. Notes validation
        var noteFailures = new List<string>();
        for (var i = 0; i < entries.Count; i++)
        {
            var notesResult = AttendanceRules.ValidateNotes(entries[i].Notes);
            if (!notesResult.IsSuccess)
            {
                noteFailures.Add($"entries[{i}].notes: {notesResult.Error.Description}");
            }
        }

        if (noteFailures.Count > 0)
        {
            return Result.Failure<BulkMarkAttendanceResultDto>(
                Error.Validation("Validation.Failed", string.Join("; ", noteFailures)));
        }

        // 7. Single transaction: load existing records, enforce full roster on first take, upsert, commit
        var actorId = currentUserService.UserId?.ToString() ?? "system";
        var strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            dbContext.ChangeTracker.Clear();

            await using var tx = await dbContext.Database.BeginTransactionAsync(ct);

            var existingRecords = await dbContext.AttendanceRecords
                .Where(r => r.SessionId == sessionId)
                .ToDictionaryAsync(r => r.StudentId, ct);

            if (existingRecords.Count == 0 && check.Missing.Count > 0)
            {
                await tx.RollbackAsync(ct);
                return Result.Failure<BulkMarkAttendanceResultDto>(
                    Error.Conflict(
                        "Attendance.RosterIncomplete",
                        $"Initial attendance marking requires every active roster student. Missing student IDs: {string.Join(", ", check.Missing)}"));
            }

            var created = 0;
            var updated = 0;
            var unchanged = 0;

            foreach (var entry in entries)
            {
                if (existingRecords.TryGetValue(entry.StudentId, out var existing))
                {
                    var notesUnchanged = string.Equals(existing.Notes, entry.Notes, StringComparison.Ordinal);
                    if (existing.Status == entry.Status && notesUnchanged)
                    {
                        unchanged++;
                        continue;
                    }

                    existing.Status = entry.Status;
                    existing.Notes = entry.Notes;
                    existing.UpdatedBy = actorId;
                    existing.UpdatedAt = now;
                    updated++;
                }
                else
                {
                    var record = new AttendanceRecord
                    {
                        Id = Guid.NewGuid(),
                        SessionId = sessionId,
                        StudentId = entry.StudentId,
                        Status = entry.Status,
                        Notes = entry.Notes,
                        MarkedBy = actorId,
                        MarkedAt = now
                    };

                    dbContext.AttendanceRecords.Add(record);
                    existingRecords[entry.StudentId] = record;
                    created++;
                }
            }

            try
            {
                if (created > 0 || updated > 0)
                {
                    await dbContext.SaveChangesAsync(ct);
                }

                await tx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return Result.Failure<BulkMarkAttendanceResultDto>(
                    Error.Conflict(
                        "Attendance.ConcurrentUpdate",
                        "Attendance records were modified concurrently. Please retry."));
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return Result.Failure<BulkMarkAttendanceResultDto>(
                    Error.Conflict(
                        "Attendance.ConcurrentUpdate",
                        "Attendance records were modified concurrently. Please retry."));
            }

            var counts = new AttendanceCounts(
                Present: existingRecords.Values.Count(r => r.Status == AttendanceStatus.Present),
                Absent: existingRecords.Values.Count(r => r.Status == AttendanceStatus.Absent),
                Late: existingRecords.Values.Count(r => r.Status == AttendanceStatus.Late),
                Excused: existingRecords.Values.Count(r => r.Status == AttendanceStatus.Excused));

            return Result.Success(new BulkMarkAttendanceResultDto(
                sessionId,
                counts,
                created,
                updated,
                unchanged));
        });
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        return ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627);
    }
}
