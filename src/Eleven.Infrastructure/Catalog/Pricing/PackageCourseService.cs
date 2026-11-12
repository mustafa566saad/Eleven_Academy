using System.Data;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Pricing;

public class PackageCourseService(
    ElevenDbContext dbContext,
    ILogger<PackageCourseService> logger) : IPackageCourseService
{
    public async Task<Result<IReadOnlyList<PackageCourseDto>>> GetCoursesAsync(
        Guid packageId,
        CancellationToken cancellationToken = default)
    {
        var packageExists = await dbContext.Packages
            .AnyAsync(p => p.Id == packageId, cancellationToken);

        if (!packageExists)
        {
            return Result.Failure<IReadOnlyList<PackageCourseDto>>(
                Error.NotFound("Package.NotFound", $"Package with ID '{packageId}' was not found."));
        }

        var list = await dbContext.PackageCourses
            .AsNoTracking()
            .Where(pc => pc.PackageId == packageId)
            .OrderBy(pc => pc.DisplayOrder)
            .Include(pc => pc.Course)
                .ThenInclude(c => c!.Translations)
            .ToListAsync(cancellationToken);

        var dtos = list.Select(MapToDto).ToList();
        return Result.Success<IReadOnlyList<PackageCourseDto>>(dtos);
    }

    public async Task<Result<IReadOnlyList<PackageCourseDto>>> AssignCoursesAsync(
        Guid packageId,
        IReadOnlyList<Guid> courseIds,
        CancellationToken cancellationToken = default)
    {
        var packageExists = await dbContext.Packages
            .AnyAsync(p => p.Id == packageId, cancellationToken);

        if (!packageExists)
        {
            return Result.Failure<IReadOnlyList<PackageCourseDto>>(
                Error.NotFound("Package.NotFound", $"Package with ID '{packageId}' was not found."));
        }

        if (courseIds is null || courseIds.Count < 1)
        {
            return Result.Failure<IReadOnlyList<PackageCourseDto>>(
                Error.Validation("PackageCourse.MinimumRequired", "At least one course is required in a package."));
        }

        if (courseIds.Distinct().Count() != courseIds.Count)
        {
            return Result.Failure<IReadOnlyList<PackageCourseDto>>(
                Error.Validation("PackageCourse.DuplicateCourses", "Duplicate course IDs are not allowed in a package."));
        }

        var distinctIds = courseIds.Distinct().ToList();
        var validCourses = await dbContext.Courses
            .AsNoTracking()
            .Where(c => distinctIds.Contains(c.Id))
            .ToListAsync(cancellationToken);

        var courseMap = validCourses.ToDictionary(c => c.Id);
        foreach (var id in distinctIds)
        {
            if (!courseMap.ContainsKey(id))
            {
                return Result.Failure<IReadOnlyList<PackageCourseDto>>(
                    Error.Validation("PackageCourse.CourseNotFound", $"Course with ID '{id}' was not found or is deleted."));
            }
        }

        if (dbContext.Database.IsRelational())
        {
            var executionStrategy = dbContext.Database.CreateExecutionStrategy();
            await executionStrategy.ExecuteAsync(async () =>
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);

                var existingLinks = await dbContext.PackageCourses
                    .Where(pc => pc.PackageId == packageId)
                    .ToListAsync(cancellationToken);

                dbContext.PackageCourses.RemoveRange(existingLinks);

                for (var i = 0; i < courseIds.Count; i++)
                {
                    dbContext.PackageCourses.Add(new PackageCourse
                    {
                        PackageId = packageId,
                        CourseId = courseIds[i],
                        DisplayOrder = i + 1
                    });
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
        }
        else
        {
            var existingLinks = await dbContext.PackageCourses
                .Where(pc => pc.PackageId == packageId)
                .ToListAsync(cancellationToken);

            dbContext.PackageCourses.RemoveRange(existingLinks);

            for (var i = 0; i < courseIds.Count; i++)
            {
                dbContext.PackageCourses.Add(new PackageCourse
                {
                    PackageId = packageId,
                    CourseId = courseIds[i],
                    DisplayOrder = i + 1
                });
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Assigned {Count} courses to package {PackageId}", courseIds.Count, packageId);

        return await GetCoursesAsync(packageId, cancellationToken);
    }

    private static PackageCourseDto MapToDto(PackageCourse pc)
    {
        var course = pc.Course;
        var title = course?.Translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase))?.Title
            ?? course?.Translations.FirstOrDefault()?.Title
            ?? string.Empty;

        return new PackageCourseDto(
            pc.CourseId,
            course?.Slug ?? string.Empty,
            title,
            pc.DisplayOrder);
    }
}
