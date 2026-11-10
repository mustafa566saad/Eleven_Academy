using Eleven.Application.Common.Interfaces;
using Eleven.Application.Instructors.DTOs;
using Eleven.Application.Instructors.Mappers;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Services;

public class InstructorService : IInstructorService
{
    private readonly ElevenDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IDisplayOrderReorderer _displayOrderReorderer;
    private readonly IEntityImageUploadService _imageUploadService;
    private readonly ILogger<InstructorService> _logger;

    public InstructorService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        IDisplayOrderReorderer displayOrderReorderer,
        IEntityImageUploadService imageUploadService,
        ILogger<InstructorService> logger)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _dateTimeProvider = dateTimeProvider ?? throw new ArgumentNullException(nameof(dateTimeProvider));
        _displayOrderReorderer = displayOrderReorderer ?? throw new ArgumentNullException(nameof(displayOrderReorderer));
        _imageUploadService = imageUploadService ?? throw new ArgumentNullException(nameof(imageUploadService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Result<PagedResult<AdminInstructorDto>>> GetAdminInstructorsAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _dbContext.Instructors
            .AsNoTracking();

        if (isActive.HasValue)
        {
            query = query.Where(i => i.IsActive == isActive.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(i => i.DisplayOrder)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(i => i.Translations)
            .ToListAsync(cancellationToken);

        var dtos = items.Select(InstructorMapper.ToAdminDto).ToList();
        return Result.Success(new PagedResult<AdminInstructorDto>(dtos, totalCount, page, pageSize));
    }

    public async Task<Result<AdminInstructorDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var instructor = await _dbContext.Instructors
            .Include(i => i.Translations)
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (instructor is null)
        {
            return Result.Failure<AdminInstructorDto>(
                Error.NotFound("Instructor.NotFound", $"Instructor with ID '{id}' was not found."));
        }

        return Result.Success(InstructorMapper.ToAdminDto(instructor));
    }

    public async Task<Result<AdminInstructorDto>> CreateAsync(
        Guid? userId,
        int? displayOrder,
        bool isActive,
        IReadOnlyList<InstructorTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var arTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Name))
        {
            return Result.Failure<AdminInstructorDto>(
                Error.Validation("Instructor.ArabicRequired", "Arabic translation ('ar') is required with a non-empty name."));
        }

        var enTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        var enName = !string.IsNullOrWhiteSpace(enTrans?.Name) ? enTrans.Name.Trim() : arTrans.Name.Trim();
        var enBio = !string.IsNullOrWhiteSpace(enTrans?.Bio) ? enTrans.Bio.Trim() : arTrans.Bio?.Trim();
        var enSpec = !string.IsNullOrWhiteSpace(enTrans?.Specialization) ? enTrans.Specialization.Trim() : arTrans.Specialization?.Trim();

        int order;
        if (displayOrder.HasValue && displayOrder.Value > 0)
        {
            order = displayOrder.Value;
        }
        else
        {
            order = await _displayOrderReorderer.GetNextOrderAsync(_dbContext.Instructors, cancellationToken);
        }

        var instructor = new Instructor
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DisplayOrder = order,
            IsActive = isActive,
            CreatedAt = _dateTimeProvider.UtcNow,
            Translations = new List<InstructorTranslation>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "ar",
                    Name = arTrans.Name.Trim(),
                    Bio = arTrans.Bio?.Trim(),
                    Specialization = arTrans.Specialization?.Trim()
                },
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "en",
                    Name = enName,
                    Bio = enBio,
                    Specialization = enSpec
                }
            }
        };

        _dbContext.Instructors.Add(instructor);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created new instructor {Id} with order {DisplayOrder}", instructor.Id, instructor.DisplayOrder);
        return Result.Success(InstructorMapper.ToAdminDto(instructor));
    }

    public async Task<Result<AdminInstructorDto>> UpdateAsync(
        Guid id,
        Guid? userId,
        int displayOrder,
        bool isActive,
        IReadOnlyList<InstructorTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var instructor = await _dbContext.Instructors
            .Include(i => i.Translations)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (instructor is null)
        {
            return Result.Failure<AdminInstructorDto>(
                Error.NotFound("Instructor.NotFound", $"Instructor with ID '{id}' was not found."));
        }

        var arTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Name))
        {
            return Result.Failure<AdminInstructorDto>(
                Error.Validation("Instructor.ArabicRequired", "Arabic translation ('ar') is required with a non-empty name."));
        }

        var enTrans = translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        var enName = !string.IsNullOrWhiteSpace(enTrans?.Name) ? enTrans.Name.Trim() : arTrans.Name.Trim();
        var enBio = !string.IsNullOrWhiteSpace(enTrans?.Bio) ? enTrans.Bio.Trim() : arTrans.Bio?.Trim();
        var enSpec = !string.IsNullOrWhiteSpace(enTrans?.Specialization) ? enTrans.Specialization.Trim() : arTrans.Specialization?.Trim();

        instructor.UserId = userId;
        instructor.DisplayOrder = displayOrder;
        instructor.IsActive = isActive;
        instructor.UpdatedAt = _dateTimeProvider.UtcNow;

        // Upsert Arabic translation
        var existingAr = instructor.Translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (existingAr is not null)
        {
            existingAr.Name = arTrans.Name.Trim();
            existingAr.Bio = arTrans.Bio?.Trim();
            existingAr.Specialization = arTrans.Specialization?.Trim();
        }
        else
        {
            instructor.Translations.Add(new InstructorTranslation
            {
                Id = Guid.NewGuid(),
                LanguageCode = "ar",
                Name = arTrans.Name.Trim(),
                Bio = arTrans.Bio?.Trim(),
                Specialization = arTrans.Specialization?.Trim()
            });
        }

        // Upsert English translation
        var existingEn = instructor.Translations.FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        if (existingEn is not null)
        {
            existingEn.Name = enName;
            existingEn.Bio = enBio;
            existingEn.Specialization = enSpec;
        }
        else
        {
            instructor.Translations.Add(new InstructorTranslation
            {
                Id = Guid.NewGuid(),
                LanguageCode = "en",
                Name = enName,
                Bio = enBio,
                Specialization = enSpec
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Updated instructor {Id}", instructor.Id);

        return Result.Success(InstructorMapper.ToAdminDto(instructor));
    }

    public async Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var instructor = await _dbContext.Instructors
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (instructor is null)
        {
            return Result.Failure(
                Error.NotFound("Instructor.NotFound", $"Instructor with ID '{id}' was not found."));
        }

        _dbContext.Instructors.Remove(instructor);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Soft-deleted instructor {Id}", id);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<AdminInstructorDto>>> ReorderAsync(
        IReadOnlyList<Guid> orderedIds,
        CancellationToken cancellationToken = default)
    {
        var reorderResult = await _displayOrderReorderer.ReorderAsync(
            _dbContext.Instructors,
            orderedIds,
            cancellationToken);

        if (!reorderResult.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<AdminInstructorDto>>(reorderResult.Error);
        }

        var updatedInstructors = await _dbContext.Instructors
            .Include(i => i.Translations)
            .AsNoTracking()
            .OrderBy(i => i.DisplayOrder)
            .ToListAsync(cancellationToken);

        var dtos = updatedInstructors.Select(InstructorMapper.ToAdminDto).ToList();
        return Result.Success<IReadOnlyList<AdminInstructorDto>>(dtos);
    }

    public async Task<Result<PagedResult<InstructorDto>>> GetPublicInstructorsAsync(
        string language,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var lang = (language ?? "ar").Trim().ToLowerInvariant();

        var query = _dbContext.Instructors
            .AsNoTracking()
            .Where(i => i.IsActive);

        var totalCount = await query.CountAsync(cancellationToken);

        // Load only the requested language + ar rows
        var items = await query
            .OrderBy(i => i.DisplayOrder)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(i => i.Translations.Where(t => t.LanguageCode == "ar" || t.LanguageCode == lang))
            .ToListAsync(cancellationToken);

        var dtos = items.Select(i => InstructorMapper.ToPublicDto(i, lang)).ToList();
        return Result.Success(new PagedResult<InstructorDto>(dtos, totalCount, page, pageSize));
    }

    public async Task<Result<AdminInstructorDto>> UploadPhotoAsync(
        Guid id,
        Stream stream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var instructor = await _dbContext.Instructors
            .Include(i => i.Translations)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (instructor is null)
        {
            return Result.Failure<AdminInstructorDto>(
                Error.NotFound("Instructor.NotFound", $"Instructor with ID '{id}' was not found."));
        }

        var uploadResult = await _imageUploadService.UploadImageAsync(
            stream,
            fileName,
            contentType,
            "public/instructors",
            instructor.PhotoKey,
            cancellationToken);

        if (!uploadResult.IsSuccess)
        {
            return Result.Failure<AdminInstructorDto>(uploadResult.Error);
        }

        instructor.PhotoKey = uploadResult.Value;
        instructor.UpdatedAt = _dateTimeProvider.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Updated photo for instructor {Id} with key {Key}", instructor.Id, instructor.PhotoKey);
        return Result.Success(InstructorMapper.ToAdminDto(instructor));
    }

    public async Task<Result> DeletePhotoAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var instructor = await _dbContext.Instructors
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (instructor is null)
        {
            return Result.Failure(
                Error.NotFound("Instructor.NotFound", $"Instructor with ID '{id}' was not found."));
        }

        if (!string.IsNullOrWhiteSpace(instructor.PhotoKey))
        {
            await _imageUploadService.DeleteImageAsync(instructor.PhotoKey, cancellationToken);
            instructor.PhotoKey = null;
            instructor.UpdatedAt = _dateTimeProvider.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
