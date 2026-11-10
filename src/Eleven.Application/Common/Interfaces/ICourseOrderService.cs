using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Service interface governing course catalog display order.
/// </summary>
public interface ICourseOrderService
{
    /// <summary>
    /// Reorders the course catalog atomically within a RepeatableRead transaction.
    /// </summary>
    Task<Result<IReadOnlyList<AdminCourseDto>>> ReorderAsync(
        IReadOnlyList<Guid> orderedIds,
        CancellationToken cancellationToken = default);
}

