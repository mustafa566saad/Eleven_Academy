using Eleven.Application.Common.Interfaces;
using Eleven.Application.Gallery.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Services;

public class GalleryService : IGalleryService
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".webp"
    };

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/gif", "image/webp"
    };

    private readonly ElevenDbContext _dbContext;
    private readonly IFileStorage _fileStorage;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<GalleryService> _logger;

    public GalleryService(
        ElevenDbContext dbContext,
        IFileStorage fileStorage,
        IDateTimeProvider dateTimeProvider,
        ILogger<GalleryService> logger)
    {
        _dbContext = dbContext;
        _fileStorage = fileStorage;
        _dateTimeProvider = dateTimeProvider;
        _logger = logger;
    }

    public async Task<IReadOnlyList<GalleryDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.Galleries
            .AsNoTracking()
            .OrderBy(g => g.DisplayOrder)
            .ToListAsync(cancellationToken);

        return items
            .Select(MapToDto)
            .ToList();
    }

    public async Task<GalleryDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.Galleries
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

        return item is not null ? MapToDto(item) : null;
    }

    public async Task<Result<GalleryDto>> UploadAsync(
        Stream stream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return Result<GalleryDto>.Failure(Error.Validation("Gallery.FileNameRequired", "File name is required."));
        }

        var extension = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            return Result<GalleryDto>.Failure(Error.Validation(
                "Gallery.InvalidExtension",
                "Only image files (.jpg, .jpeg, .png, .gif, .webp) are allowed."));
        }

        if (string.IsNullOrWhiteSpace(contentType) || !AllowedContentTypes.Contains(contentType))
        {
            return Result<GalleryDto>.Failure(Error.Validation(
                "Gallery.InvalidContentType",
                "Only image content types (image/jpeg, image/png, image/gif, image/webp) are allowed."));
        }

        if (stream is null || (stream.CanSeek && stream.Length == 0))
        {
            return Result<GalleryDto>.Failure(Error.Validation("Gallery.EmptyFile", "File cannot be empty."));
        }

        string fileKey;
        try
        {
            fileKey = await _fileStorage.SaveAsync(stream, fileName, contentType, "public/gallery", cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Result<GalleryDto>.Failure(Error.Validation("Gallery.InvalidFile", ex.Message));
        }

        var maxOrder = await _dbContext.Galleries
            .MaxAsync(g => (int?)g.DisplayOrder, cancellationToken) ?? 0;

        var galleryItem = new Gallery
        {
            Id = Guid.NewGuid(),
            FileKey = fileKey,
            DisplayOrder = maxOrder + 1,
            CreatedAt = _dateTimeProvider.UtcNow
        };

        _dbContext.Galleries.Add(galleryItem);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Uploaded gallery image {Id} with file key {FileKey} at order {DisplayOrder}",
            galleryItem.Id, galleryItem.FileKey, galleryItem.DisplayOrder);

        return Result<GalleryDto>.Success(MapToDto(galleryItem));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.Galleries
            .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

        if (item is null)
        {
            return Result.Failure(Error.NotFound("Gallery.NotFound", $"Gallery item with ID '{id}' was not found."));
        }

        _dbContext.Galleries.Remove(item);
        await _dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            await _fileStorage.DeleteAsync(item.FileKey, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete physical file {FileKey} for gallery item {Id}", item.FileKey, id);
        }

        _logger.LogInformation("Deleted gallery item {Id} and file {FileKey}", id, item.FileKey);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<GalleryDto>>> ReorderAsync(
        IReadOnlyList<Guid> orderedIds,
        CancellationToken cancellationToken = default)
    {
        if (orderedIds is null || orderedIds.Count == 0)
        {
            return Result<IReadOnlyList<GalleryDto>>.Failure(
                Error.Validation("Gallery.EmptyReorderList", "Ordered IDs list cannot be empty."));
        }

        if (orderedIds.Distinct().Count() != orderedIds.Count)
        {
            return Result<IReadOnlyList<GalleryDto>>.Failure(
                Error.Validation("Gallery.DuplicateIds", "Ordered IDs list cannot contain duplicate IDs."));
        }

        var allItems = await _dbContext.Galleries.ToListAsync(cancellationToken);
        var itemMap = allItems.ToDictionary(i => i.Id);

        var missingId = orderedIds.FirstOrDefault(id => !itemMap.ContainsKey(id));
        if (missingId != Guid.Empty && !itemMap.ContainsKey(missingId))
        {
            return Result<IReadOnlyList<GalleryDto>>.Failure(
                Error.NotFound("Gallery.ItemNotFound", $"Gallery item with ID '{missingId}' was not found."));
        }

        if (orderedIds.Count != allItems.Count)
        {
            return Result<IReadOnlyList<GalleryDto>>.Failure(
                Error.Validation("Gallery.IncompleteList", "The reorder request must contain all existing gallery items."));
        }

        for (var i = 0; i < orderedIds.Count; i++)
        {
            itemMap[orderedIds[i]].DisplayOrder = i + 1;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Reordered {Count} gallery items successfully", orderedIds.Count);

        var orderedResult = allItems
            .OrderBy(i => i.DisplayOrder)
            .Select(MapToDto)
            .ToList();

        return Result<IReadOnlyList<GalleryDto>>.Success(orderedResult);
    }

    private static GalleryDto MapToDto(Gallery gallery)
    {
        return new GalleryDto(
            gallery.Id,
            gallery.FileKey,
            $"/api/v1/files/{gallery.FileKey}",
            gallery.DisplayOrder,
            gallery.CreatedAt);
    }
}
