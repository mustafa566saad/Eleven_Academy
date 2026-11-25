using System.Data;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog;

public class CourseInstructorService : ICourseInstructorService
{
    private readonly ElevenDbContext _dbContext;
    private readonly ILogger<CourseInstructorService> _logger;
    private readonly ICurrentUserService _currentUserService;

    public CourseInstructorService(
        ElevenDbContext dbContext,
        ILogger<CourseInstructorService> logger,
        ICurrentUserService currentUserService)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
    }

    public async Task<Result<IReadOnlyList<CourseInstructorDto>>> GetInstructorsAsync(
        Guid courseId,
        CancellationToken cancellationToken = default)
    {
        if (_currentUserService.IsAuthenticated
            && _currentUserService.Roles.Contains(Roles.Student, StringComparer.OrdinalIgnoreCase)
            && !_currentUserService.Roles.Contains(Roles.Admin, StringComparer.OrdinalIgnoreCase)
            && !_currentUserService.Roles.Contains(Roles.SuperAdmin, StringComparer.OrdinalIgnoreCase)
            && !_currentUserService.Roles.Contains(Roles.Instructor, StringComparer.OrdinalIgnoreCase))
        {
            return Result.Failure<IReadOnlyList<CourseInstructorDto>>(
                Error.Forbidden("Access.Forbidden", "Students cannot access administrative course instructor assignments."));
        }

        var courseExists = await _dbContext.Courses
            .AnyAsync(c => c.Id == courseId, cancellationToken);

        if (!courseExists)
        {
            return Result.Failure<IReadOnlyList<CourseInstructorDto>>(
                Error.NotFound("Course.NotFound", $"Course with ID '{courseId}' was not found."));
        }

        var list = await _dbContext.CourseInstructors
            .AsNoTracking()
            .Where(ci => ci.CourseId == courseId)
            .OrderBy(ci => ci.DisplayOrder)
            .Include(ci => ci.Instructor)
                .ThenInclude(i => i!.Translations)
            .ToListAsync(cancellationToken);

        var dtos = list.Select(MapToDto).ToList();
        return Result.Success<IReadOnlyList<CourseInstructorDto>>(dtos);
    }

    public async Task<Result<IReadOnlyList<CourseInstructorDto>>> AssignInstructorsAsync(
        Guid courseId,
        IReadOnlyList<Guid> instructorIds,
        CancellationToken cancellationToken = default)
    {
        var courseExists = await _dbContext.Courses
            .AnyAsync(c => c.Id == courseId, cancellationToken);

        if (!courseExists)
        {
            return Result.Failure<IReadOnlyList<CourseInstructorDto>>(
                Error.NotFound("Course.NotFound", $"Course with ID '{courseId}' was not found."));
        }

        if (instructorIds.Count > 0)
        {
            var distinctIds = instructorIds.Distinct().ToList();
            var validInstructors = await _dbContext.Instructors
                .AsNoTracking()
                .Where(i => distinctIds.Contains(i.Id))
                .ToListAsync(cancellationToken);

            var instructorMap = validInstructors.ToDictionary(i => i.Id);

            foreach (var id in distinctIds)
            {
                if (!instructorMap.TryGetValue(id, out var instructor))
                {
                    return Result.Failure<IReadOnlyList<CourseInstructorDto>>(
                        Error.Validation("CourseInstructor.NotFound", $"Instructor with ID '{id}' was not found."));
                }

                if (!instructor.IsActive)
                {
                    return Result.Failure<IReadOnlyList<CourseInstructorDto>>(
                        Error.Validation("CourseInstructor.Inactive", $"Instructor with ID '{id}' is inactive and cannot be assigned to courses."));
                }
            }
        }

        if (_dbContext.Database.IsRelational())
        {
            var executionStrategy = _dbContext.Database.CreateExecutionStrategy();
            await executionStrategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);

                var existingLinks = await _dbContext.CourseInstructors
                    .Where(ci => ci.CourseId == courseId)
                    .ToListAsync(cancellationToken);

                _dbContext.CourseInstructors.RemoveRange(existingLinks);

                for (var i = 0; i < instructorIds.Count; i++)
                {
                    _dbContext.CourseInstructors.Add(new CourseInstructor
                    {
                        CourseId = courseId,
                        InstructorId = instructorIds[i],
                        DisplayOrder = i + 1,
                        IsPrimary = i == 0
                    });
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });
        }
        else
        {
            var existingLinks = await _dbContext.CourseInstructors
                .Where(ci => ci.CourseId == courseId)
                .ToListAsync(cancellationToken);

            _dbContext.CourseInstructors.RemoveRange(existingLinks);

            for (var i = 0; i < instructorIds.Count; i++)
            {
                _dbContext.CourseInstructors.Add(new CourseInstructor
                {
                    CourseId = courseId,
                    InstructorId = instructorIds[i],
                    DisplayOrder = i + 1,
                    IsPrimary = i == 0
                });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation("Assigned {Count} instructors to course {CourseId}", instructorIds.Count, courseId);

        return await GetInstructorsAsync(courseId, cancellationToken);
    }

    private static CourseInstructorDto MapToDto(CourseInstructor ci)
    {
        var instructor = ci.Instructor;
        var name = instructor?.Translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase))?.Name
            ?? instructor?.Translations.FirstOrDefault()?.Name
            ?? string.Empty;

        var photoKey = instructor?.PhotoKey;
        var photoUrl = !string.IsNullOrWhiteSpace(photoKey)
            ? $"/api/v1/files/{photoKey}"
            : null;

        return new CourseInstructorDto(
            ci.InstructorId,
            name,
            photoKey,
            photoUrl,
            ci.DisplayOrder,
            ci.IsPrimary);
    }
}
