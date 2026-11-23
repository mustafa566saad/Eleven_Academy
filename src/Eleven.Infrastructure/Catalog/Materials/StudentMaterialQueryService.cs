using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Cohorts.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Catalog.Materials;

public class StudentMaterialQueryService(
    ElevenDbContext dbContext,
    ICurrentUserService currentUserService,
    IEnrollmentAccessService accessService) : IStudentMaterialQueryService
{
    public async Task<Result<PagedResult<StudentMaterialDto>>> GetCohortMaterialsAsync(
        Guid cohortId,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var studentId = currentUserService.UserId;
        if (!studentId.HasValue)
        {
            return Result.Failure<PagedResult<StudentMaterialDto>>(
                Error.Unauthorized("Auth.Unauthorized", "User is not authenticated."));
        }

        var decision = await accessService.CheckAsync(studentId.Value, cohortId, ct);
        switch (decision)
        {
            case AccessDecision.DeniedOverdue:
                return Result.Failure<PagedResult<StudentMaterialDto>>(
                    Error.Forbidden("Access.PaymentOverdue", "Enrollment payment is overdue."));
            case AccessDecision.DeniedStatus:
                return Result.Failure<PagedResult<StudentMaterialDto>>(
                    Error.Forbidden("Access.NotActive", "Enrollment is not active."));
            case AccessDecision.NotEnrolled:
                return Result.Failure<PagedResult<StudentMaterialDto>>(
                    Error.Forbidden("Access.NotEnrolled", "Student is not enrolled in this cohort."));
            case AccessDecision.Allowed:
                break;
            default:
                return Result.Failure<PagedResult<StudentMaterialDto>>(
                    Error.Forbidden("Access.Forbidden", "Access denied."));
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.Materials
            .AsNoTracking()
            .Where(m => m.CohortId == cohortId);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(m => m.DisplayOrder)
            .ThenBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new StudentMaterialDto(
                m.Id,
                m.Title,
                m.Description,
                m.Type,
                m.OriginalFileName,
                m.SizeBytes,
                "/api/v1/files/" + m.FileKey,
                m.CreatedAt))
            .ToListAsync(ct);

        return Result.Success(new PagedResult<StudentMaterialDto>(items, totalCount, page, pageSize));
    }
}
