using Eleven.Application.Auditing.DTOs;
using Eleven.Application.Auditing.Interfaces;
using Eleven.Domain.Common;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Auditing;

public sealed class AuditLogQueryService(ElevenDbContext dbContext) : IAuditLogQueryService
{
    public async Task<Result<PagedResult<AuditLogItemDto>>> GetAuditLogsAsync(
        AuditLogQuery query,
        CancellationToken cancellationToken = default)
    {
        if (query.From.HasValue && query.To.HasValue && query.From.Value > query.To.Value)
        {
            return Result.Failure<PagedResult<AuditLogItemDto>>(
                Error.Validation("Audit.InvalidDateRange", "'from' must be less than or equal to 'to'."));
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var baseQuery = dbContext.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.EntityName))
        {
            var normalizedEntity = query.EntityName.Trim().ToLower();
            baseQuery = baseQuery.Where(x => x.EntityName.ToLower() == normalizedEntity);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityId))
        {
            var entityId = query.EntityId.Trim();
            baseQuery = baseQuery.Where(x => x.EntityId == entityId);
        }

        if (query.Action.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Action == query.Action.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.ChangedBy))
        {
            var changedBy = query.ChangedBy.Trim();
            baseQuery = baseQuery.Where(x => x.ChangedBy == changedBy);
        }

        if (query.From.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.OccurredAt >= query.From.Value);
        }

        if (query.To.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.OccurredAt <= query.To.Value);
        }

        var totalCount = await baseQuery.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return Result.Success(PagedResult<AuditLogItemDto>.Empty(page, pageSize));
        }

        var items = await baseQuery
            .OrderByDescending(x => x.OccurredAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AuditLogItemDto(
                x.Id,
                x.EntityName,
                x.EntityId,
                x.Action,
                x.OldValues,
                x.NewValues,
                x.ChangedBy,
                x.OccurredAt,
                x.IpAddress))
            .ToListAsync(cancellationToken);

        return Result.Success(new PagedResult<AuditLogItemDto>(items, totalCount, page, pageSize));
    }
}
