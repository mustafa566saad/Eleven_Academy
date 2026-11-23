using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Uploads;
using Eleven.Application.Materials.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Materials;

public class MaterialService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    IUploadService uploadService,
    IDateTimeProvider dateTimeProvider,
    ICurrentUserService currentUserService,
    ILogger<MaterialService> logger) : IMaterialService
{
    public async Task<Result<MaterialDto>> CreateAsync(
        Guid cohortId,
        string title,
        string? description,
        MaterialType type,
        Stream fileStream,
        string fileName,
        CancellationToken ct = default)
    {
        var authResult = await ownershipService.EnsureCanManageCohortAsync(cohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<MaterialDto>(authResult.Error);
        }

        var cohortExists = await dbContext.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.Id == cohortId, ct);

        if (!cohortExists)
        {
            return Result.Failure<MaterialDto>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{cohortId}' was not found."));
        }

        var uploadResult = await uploadService.SaveAsync(
            UploadCategory.Materials,
            $"private/materials/{cohortId}",
            fileStream,
            fileName,
            ct);

        if (!uploadResult.IsSuccess)
        {
            return Result.Failure<MaterialDto>(uploadResult.Error);
        }

        var stored = uploadResult.Value;

        try
        {
            var maxOrder = await dbContext.Materials
                .AsNoTracking()
                .Where(m => m.CohortId == cohortId)
                .Select(m => (int?)m.DisplayOrder)
                .MaxAsync(ct) ?? 0;

            var actorId = currentUserService.UserId?.ToString();
            var now = dateTimeProvider.UtcNowOffset;

            var material = new Material
            {
                Id = Guid.NewGuid(),
                CohortId = cohortId,
                Title = title.Trim(),
                Description = description?.Trim(),
                Type = type,
                FileKey = stored.Key,
                OriginalFileName = stored.OriginalFileName,
                SizeBytes = stored.SizeBytes,
                DisplayOrder = maxOrder + 1,
                UploadedBy = actorId,
                CreatedBy = actorId,
                CreatedAt = now
            };

            dbContext.Materials.Add(material);
            await dbContext.SaveChangesAsync(ct);

            logger.LogInformation("Created material {MaterialId} for cohort {CohortId}", material.Id, cohortId);

            return Result.Success(ToDto(material));
        }
        catch
        {
            await uploadService.DeleteAsync([stored.Key], CancellationToken.None);
            throw;
        }
    }

    public async Task<Result<PagedResult<MaterialDto>>> GetByCohortAsync(
        Guid cohortId,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var authResult = await ownershipService.EnsureCanManageCohortAsync(cohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<PagedResult<MaterialDto>>(authResult.Error);
        }

        var cohortExists = await dbContext.Cohorts
            .AsNoTracking()
            .AnyAsync(c => c.Id == cohortId, ct);

        if (!cohortExists)
        {
            return Result.Failure<PagedResult<MaterialDto>>(
                Error.NotFound("Cohort.NotFound", $"Cohort '{cohortId}' was not found."));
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
            .Select(m => new MaterialDto(
                m.Id,
                m.CohortId,
                m.Title,
                m.Description,
                m.Type,
                m.OriginalFileName,
                m.SizeBytes,
                m.DisplayOrder,
                "/api/v1/files/" + m.FileKey,
                m.UploadedBy,
                m.CreatedAt,
                m.UpdatedAt))
            .ToListAsync(ct);

        return Result.Success(new PagedResult<MaterialDto>(items, totalCount, page, pageSize));
    }

    public async Task<Result<MaterialDto>> UpdateMetadataAsync(
        Guid id,
        string title,
        string? description,
        MaterialType type,
        int displayOrder,
        CancellationToken ct = default)
    {
        var material = await dbContext.Materials
            .FirstOrDefaultAsync(m => m.Id == id, ct);

        if (material is null)
        {
            return Result.Failure<MaterialDto>(
                Error.NotFound("Material.NotFound", $"Material '{id}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(material.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<MaterialDto>(authResult.Error);
        }

        material.Title = title.Trim();
        material.Description = description?.Trim();
        material.Type = type;
        material.DisplayOrder = displayOrder;
        material.UpdatedAt = dateTimeProvider.UtcNowOffset;
        material.UpdatedBy = currentUserService.UserId?.ToString();

        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation("Updated material metadata {MaterialId} for cohort {CohortId}", material.Id, material.CohortId);

        return Result.Success(ToDto(material));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken ct = default)
    {
        var material = await dbContext.Materials
            .FirstOrDefaultAsync(m => m.Id == id, ct);

        if (material is null)
        {
            return Result.Failure(
                Error.NotFound("Material.NotFound", $"Material '{id}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(material.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure(authResult.Error);
        }

        var fileKey = material.FileKey;
        var now = dateTimeProvider.UtcNowOffset;

        material.IsDeleted = true;
        material.DeletedAt = now;
        material.UpdatedAt = now;
        material.UpdatedBy = currentUserService.UserId?.ToString();

        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation("Soft-deleted material {MaterialId} for cohort {CohortId}", material.Id, material.CohortId);

        await uploadService.DeleteAsync([fileKey], ct);

        return Result.Success();
    }

    private static MaterialDto ToDto(Material material) => new(
        material.Id,
        material.CohortId,
        material.Title,
        material.Description,
        material.Type,
        material.OriginalFileName,
        material.SizeBytes,
        material.DisplayOrder,
        $"/api/v1/files/{material.FileKey}",
        material.UploadedBy,
        material.CreatedAt,
        material.UpdatedAt);
}
