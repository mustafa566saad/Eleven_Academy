using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Application.Courses.Mappers;
using Eleven.Domain.Common;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog;

public class CourseOrderService(
    ElevenDbContext dbContext,
    IDisplayOrderReorderer displayOrderReorderer) : ICourseOrderService
{
    public async Task<Result<IReadOnlyList<AdminCourseDto>>> ReorderAsync(
        IReadOnlyList<Guid> orderedIds,
        CancellationToken cancellationToken = default)
    {
        var reorderResult = await displayOrderReorderer.ReorderAsync(
            dbContext.Courses,
            orderedIds,
            cancellationToken);

        if (!reorderResult.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<AdminCourseDto>>(reorderResult.Error);
        }

        var courses = await dbContext.Courses
            .Include(c => c.Translations)
            .AsNoTracking()
            .OrderBy(c => c.DisplayOrder)
            .ToListAsync(cancellationToken);

        var dtos = courses.Select(CourseMapper.ToAdminDto).ToList();
        return Result.Success<IReadOnlyList<AdminCourseDto>>(dtos);
    }
}

