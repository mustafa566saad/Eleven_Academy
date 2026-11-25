using Eleven.Application.Auditing.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Auditing.Interfaces;

public interface IAuditLogQueryService
{
    Task<Result<PagedResult<AuditLogItemDto>>> GetAuditLogsAsync(
        AuditLogQuery query,
        CancellationToken cancellationToken = default);
}
