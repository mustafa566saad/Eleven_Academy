using Eleven.Application.Common.Interfaces;
using Eleven.Application.Testimonials.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Services;

public class TestimonialService : ITestimonialService
{
    private readonly ElevenDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<TestimonialService> _logger;

    public TestimonialService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        ILogger<TestimonialService> logger)
    {
        _dbContext = dbContext;
        _dateTimeProvider = dateTimeProvider;
        _logger = logger;
    }

    public async Task<IReadOnlyList<TestimonialDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.Testimonials
            .Include(t => t.Translations)
            .AsNoTracking()
            .OrderBy(t => t.DisplayOrder)
            .ToListAsync(cancellationToken);

        return items
            .Select(t => MapToDto(t))
            .ToList();
    }

    public async Task<IReadOnlyList<TestimonialDto>> GetPublicAsync(string language, CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.Testimonials
            .Where(t => t.IsPublished)
            .Include(t => t.Translations)
            .AsNoTracking()
            .OrderBy(t => t.DisplayOrder)
            .ToListAsync(cancellationToken);

        return items
            .Select(t => MapToDto(t, language))
            .ToList();
    }

    public async Task<TestimonialDto?> GetByIdAsync(Guid id, string? language = null, CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.Testimonials
            .Include(t => t.Translations)
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        return item is not null ? MapToDto(item, language) : null;
    }

    public async Task<Result<TestimonialDto>> CreateAsync(
        string authorName,
        string? photoStorageKey,
        int? displayOrder,
        bool isPublished,
        IReadOnlyList<TestimonialTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var arTrans = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));

        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Content))
        {
            return Result<TestimonialDto>.Failure(
                Error.Validation("Testimonial.ArabicRequired", "Arabic translation ('ar') is required with non-empty content."));
        }

        var arContent = arTrans.Content.Trim();
        var arAuthorTitle = arTrans.AuthorTitle?.Trim();

        var enTrans = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));

        var enContent = !string.IsNullOrWhiteSpace(enTrans?.Content)
            ? enTrans.Content.Trim()
            : arContent; // Fallback English to Arabic content

        var enAuthorTitle = !string.IsNullOrWhiteSpace(enTrans?.AuthorTitle)
            ? enTrans.AuthorTitle.Trim()
            : arAuthorTitle; // Fallback English to Arabic title

        int order;
        if (displayOrder.HasValue && displayOrder.Value > 0)
        {
            order = displayOrder.Value;
        }
        else
        {
            var maxOrder = await _dbContext.Testimonials
                .MaxAsync(t => (int?)t.DisplayOrder, cancellationToken) ?? 0;
            order = maxOrder + 1;
        }

        var testimonial = new Testimonial
        {
            Id = Guid.NewGuid(),
            AuthorName = authorName.Trim(),
            PhotoStorageKey = string.IsNullOrWhiteSpace(photoStorageKey) ? null : photoStorageKey.Trim(),
            DisplayOrder = order,
            IsPublished = isPublished,
            CreatedAt = _dateTimeProvider.UtcNow,
            Translations = new List<TestimonialTranslation>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "ar",
                    Content = arContent,
                    AuthorTitle = arAuthorTitle
                },
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "en",
                    Content = enContent,
                    AuthorTitle = enAuthorTitle
                }
            }
        };

        _dbContext.Testimonials.Add(testimonial);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created new testimonial {Id} by author '{AuthorName}'", testimonial.Id, testimonial.AuthorName);

        return Result<TestimonialDto>.Success(MapToDto(testimonial));
    }

    public async Task<Result<TestimonialDto>> UpdateAsync(
        Guid id,
        string authorName,
        string? photoStorageKey,
        int displayOrder,
        bool isPublished,
        IReadOnlyList<TestimonialTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var testimonial = await _dbContext.Testimonials
            .Include(t => t.Translations)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (testimonial is null)
        {
            return Result<TestimonialDto>.Failure(
                Error.NotFound("Testimonial.NotFound", $"Testimonial with ID '{id}' was not found."));
        }

        var arTrans = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));

        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Content))
        {
            return Result<TestimonialDto>.Failure(
                Error.Validation("Testimonial.ArabicRequired", "Arabic translation ('ar') is required with non-empty content."));
        }

        var arContent = arTrans.Content.Trim();
        var arAuthorTitle = arTrans.AuthorTitle?.Trim();

        var enTrans = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));

        var enContent = !string.IsNullOrWhiteSpace(enTrans?.Content)
            ? enTrans.Content.Trim()
            : arContent;

        var enAuthorTitle = !string.IsNullOrWhiteSpace(enTrans?.AuthorTitle)
            ? enTrans.AuthorTitle.Trim()
            : arAuthorTitle;

        testimonial.AuthorName = authorName.Trim();
        testimonial.PhotoStorageKey = string.IsNullOrWhiteSpace(photoStorageKey) ? null : photoStorageKey.Trim();
        testimonial.DisplayOrder = displayOrder;
        testimonial.IsPublished = isPublished;

        // Update or add Arabic translation
        var existingAr = testimonial.Translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (existingAr is not null)
        {
            existingAr.Content = arContent;
            existingAr.AuthorTitle = arAuthorTitle;
        }
        else
        {
            testimonial.Translations.Add(new TestimonialTranslation
            {
                Id = Guid.NewGuid(),
                TestimonialId = testimonial.Id,
                LanguageCode = "ar",
                Content = arContent,
                AuthorTitle = arAuthorTitle
            });
        }

        // Update or add English translation
        var existingEn = testimonial.Translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        if (existingEn is not null)
        {
            existingEn.Content = enContent;
            existingEn.AuthorTitle = enAuthorTitle;
        }
        else
        {
            testimonial.Translations.Add(new TestimonialTranslation
            {
                Id = Guid.NewGuid(),
                TestimonialId = testimonial.Id,
                LanguageCode = "en",
                Content = enContent,
                AuthorTitle = enAuthorTitle
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Updated testimonial {Id}", testimonial.Id);

        return Result<TestimonialDto>.Success(MapToDto(testimonial));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var testimonial = await _dbContext.Testimonials
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (testimonial is null)
        {
            return Result.Failure(
                Error.NotFound("Testimonial.NotFound", $"Testimonial with ID '{id}' was not found."));
        }

        _dbContext.Testimonials.Remove(testimonial);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Deleted testimonial {Id}", id);

        return Result.Success();
    }

    private static TestimonialDto MapToDto(Testimonial item, string? language = null)
    {
        var translation = !string.IsNullOrWhiteSpace(language)
            ? item.Translations.GetTranslation(language)
            : item.Translations.GetTranslation("ar") ?? item.Translations.FirstOrDefault();

        var content = translation?.Content ?? string.Empty;
        var authorTitle = translation?.AuthorTitle;
        var photoUrl = !string.IsNullOrWhiteSpace(item.PhotoStorageKey)
            ? $"/api/v1/files/{item.PhotoStorageKey}"
            : null;

        var translationDtos = item.Translations
            .Select(t => new TestimonialTranslationDto(t.LanguageCode, t.Content, t.AuthorTitle))
            .ToList();

        return new TestimonialDto(
            item.Id,
            item.AuthorName,
            authorTitle,
            content,
            item.PhotoStorageKey,
            photoUrl,
            item.DisplayOrder,
            item.IsPublished,
            item.CreatedAt,
            translationDtos);
    }
}
