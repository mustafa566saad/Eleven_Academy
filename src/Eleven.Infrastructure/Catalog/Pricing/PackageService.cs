using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Application.Pricing.Packages.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Pricing;

public class PackageService(
    ElevenDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IDisplayOrderReorderer displayOrderReorderer,
    ILogger<PackageService> logger) : IPackageService
{
    public async Task<Result<PagedResult<AdminPackageDto>>> GetAdminPackagesAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.Packages.AsNoTracking();

        if (isActive.HasValue)
        {
            query = query.Where(p => p.IsActive == isActive.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(p => p.DisplayOrder)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(p => p.Translations)
            .ToListAsync(cancellationToken);

        var dtos = items.Select(PackageMapper.ToAdminDto).ToList();
        return Result.Success(new PagedResult<AdminPackageDto>(dtos, totalCount, page, pageSize));
    }

    public async Task<Result<AdminPackageDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var package = await dbContext.Packages
            .Include(p => p.Translations)
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (package is null)
        {
            return Result.Failure<AdminPackageDto>(
                Error.NotFound("Package.NotFound", $"Package with ID '{id}' was not found."));
        }

        return Result.Success(PackageMapper.ToAdminDto(package));
    }

    public async Task<Result<AdminPackageDto>> CreateAsync(
        string slug,
        decimal price,
        bool isActive,
        int? displayOrder,
        IReadOnlyList<PackageTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var normalizedSlug = slug.Trim().ToLowerInvariant();
        var slugExists = await dbContext.Packages.AnyAsync(p => p.Slug == normalizedSlug, cancellationToken);
        if (slugExists)
        {
            return Result.Failure<AdminPackageDto>(
                Error.Conflict("Package.SlugConflict", $"A package with slug '{slug}' already exists."));
        }

        var arTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Name))
        {
            return Result.Failure<AdminPackageDto>(
                Error.Validation("Package.ArabicRequired", "Arabic translation ('ar') is required with a non-empty name."));
        }

        var enTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        var enName = !string.IsNullOrWhiteSpace(enTrans?.Name) ? enTrans.Name.Trim() : arTrans.Name.Trim();
        var enDesc = !string.IsNullOrWhiteSpace(enTrans?.Description) ? enTrans.Description.Trim() : (arTrans.Description?.Trim() ?? string.Empty);

        int order;
        if (displayOrder.HasValue && displayOrder.Value > 0)
        {
            order = displayOrder.Value;
        }
        else
        {
            order = await displayOrderReorderer.GetNextOrderAsync(dbContext.Packages, cancellationToken);
        }

        var package = new Package
        {
            Id = Guid.NewGuid(),
            Slug = normalizedSlug,
            Price = price,
            IsActive = isActive,
            DisplayOrder = order,
            CreatedAt = dateTimeProvider.UtcNow,
            Translations =
            [
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "ar",
                    Name = arTrans.Name.Trim(),
                    Description = arTrans.Description?.Trim() ?? string.Empty
                },
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "en",
                    Name = enName,
                    Description = enDesc
                }
            ]
        };

        dbContext.Packages.Add(package);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Created new package {Id} with slug {Slug}", package.Id, package.Slug);
        return Result.Success(PackageMapper.ToAdminDto(package));
    }

    public async Task<Result<AdminPackageDto>> UpdateAsync(
        Guid id,
        string slug,
        decimal price,
        bool isActive,
        int displayOrder,
        IReadOnlyList<PackageTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var package = await dbContext.Packages
            .Include(p => p.Translations)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (package is null)
        {
            return Result.Failure<AdminPackageDto>(
                Error.NotFound("Package.NotFound", $"Package with ID '{id}' was not found."));
        }

        var normalizedSlug = slug.Trim().ToLowerInvariant();
        var slugExists = await dbContext.Packages.AnyAsync(p => p.Slug == normalizedSlug && p.Id != id, cancellationToken);
        if (slugExists)
        {
            return Result.Failure<AdminPackageDto>(
                Error.Conflict("Package.SlugConflict", $"A package with slug '{slug}' already exists."));
        }

        var arTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Name))
        {
            return Result.Failure<AdminPackageDto>(
                Error.Validation("Package.ArabicRequired", "Arabic translation ('ar') is required with a non-empty name."));
        }

        var enTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        var enName = !string.IsNullOrWhiteSpace(enTrans?.Name) ? enTrans.Name.Trim() : arTrans.Name.Trim();
        var enDesc = !string.IsNullOrWhiteSpace(enTrans?.Description) ? enTrans.Description.Trim() : (arTrans.Description?.Trim() ?? string.Empty);

        package.Slug = normalizedSlug;
        package.Price = price;
        package.IsActive = isActive;
        package.DisplayOrder = displayOrder;
        package.UpdatedAt = dateTimeProvider.UtcNow;

        // Upsert Arabic translation
        var existingAr = package.Translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (existingAr is not null)
        {
            existingAr.Name = arTrans.Name.Trim();
            existingAr.Description = arTrans.Description?.Trim() ?? string.Empty;
        }
        else
        {
            package.Translations.Add(new PackageTranslation
            {
                Id = Guid.NewGuid(),
                LanguageCode = "ar",
                Name = arTrans.Name.Trim(),
                Description = arTrans.Description?.Trim() ?? string.Empty
            });
        }

        // Upsert English translation
        var existingEn = package.Translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        if (existingEn is not null)
        {
            existingEn.Name = enName;
            existingEn.Description = enDesc;
        }
        else
        {
            package.Translations.Add(new PackageTranslation
            {
                Id = Guid.NewGuid(),
                LanguageCode = "en",
                Name = enName,
                Description = enDesc
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Updated package {Id}", package.Id);

        return Result.Success(PackageMapper.ToAdminDto(package));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var package = await dbContext.Packages
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (package is null)
        {
            return Result.Failure(
                Error.NotFound("Package.NotFound", $"Package with ID '{id}' was not found."));
        }

        dbContext.Packages.Remove(package);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Soft-deleted package {Id}", id);
        return Result.Success();
    }
}
