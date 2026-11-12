using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Application.Common.Interfaces;

public interface ISessionService
{
    Task<Result<IReadOnlyList<AdminSessionDto>>> GetCohortSessionsAsync(
        Guid cohortId,
        CancellationToken cancellationToken = default);

    Task<Result<AdminSessionDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AdminSessionDto>> CreateAsync(
        Guid cohortId,
        string title,
        string? description,
        SessionType type,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        string? meetingLink,
        string? room,
        int? displayOrder,
        CancellationToken cancellationToken = default);

    Task<Result<AdminSessionDto>> UpdateAsync(
        Guid id,
        string title,
        string? description,
        SessionType type,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        string? meetingLink,
        string? room,
        int displayOrder,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<AdminSessionDto>>> ReorderCohortSessionsAsync(
        Guid cohortId,
        IReadOnlyList<Guid> orderedIds,
        CancellationToken cancellationToken = default);
}
