using Eleven.Domain.Auditing;

namespace Eleven.Application.Auditing.DTOs;

public sealed record AuditLogQuery(
    string? EntityName = null,
    string? EntityId = null,
    AuditAction? Action = null,
    string? ChangedBy = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Page = 1,
    int PageSize = 20);

public sealed record AuditLogItemDto(
    long Id,
    string EntityName,
    string EntityId,
    AuditAction Action,
    string? OldValues,
    string? NewValues,
    string? ChangedBy,
    DateTimeOffset OccurredAt,
    string? IpAddress);
