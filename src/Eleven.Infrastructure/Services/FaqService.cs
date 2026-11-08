using Eleven.Application.Common.Interfaces;
using Eleven.Application.Faq.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Services;

public class FaqService : IFaqService
{
    private readonly ElevenDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<FaqService> _logger;

    public FaqService(
        ElevenDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        ILogger<FaqService> logger)
    {
        _dbContext = dbContext;
        _dateTimeProvider = dateTimeProvider;
        _logger = logger;
    }

    public async Task<IReadOnlyList<FaqItemDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.FaqItems
            .Include(f => f.Translations)
            .AsNoTracking()
            .OrderBy(f => f.DisplayOrder)
            .ToListAsync(cancellationToken);

        return items
            .Select(f => MapToDto(f))
            .ToList();
    }

    public async Task<IReadOnlyList<FaqItemDto>> GetPublicAsync(string language, CancellationToken cancellationToken = default)
    {
        var items = await _dbContext.FaqItems
            .Where(f => f.IsPublished)
            .Include(f => f.Translations)
            .AsNoTracking()
            .OrderBy(f => f.DisplayOrder)
            .ToListAsync(cancellationToken);

        return items
            .Select(f => MapToDto(f, language))
            .ToList();
    }

    public async Task<FaqItemDto?> GetByIdAsync(Guid id, string? language = null, CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.FaqItems
            .Include(f => f.Translations)
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

        return item is not null ? MapToDto(item, language) : null;
    }

    public async Task<Result<FaqItemDto>> CreateAsync(
        int? displayOrder,
        bool isPublished,
        IReadOnlyList<FaqItemTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var arTrans = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));

        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Question) || string.IsNullOrWhiteSpace(arTrans.Answer))
        {
            return Result<FaqItemDto>.Failure(
                Error.Validation("FaqItem.ArabicRequired", "Arabic translation ('ar') is required with non-empty question and answer."));
        }

        var arQuestion = arTrans.Question.Trim();
        var arAnswer = arTrans.Answer.Trim();

        var enTrans = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));

        var enQuestion = !string.IsNullOrWhiteSpace(enTrans?.Question)
            ? enTrans.Question.Trim()
            : arQuestion;

        var enAnswer = !string.IsNullOrWhiteSpace(enTrans?.Answer)
            ? enTrans.Answer.Trim()
            : arAnswer;

        int order;
        if (displayOrder.HasValue && displayOrder.Value > 0)
        {
            order = displayOrder.Value;
        }
        else
        {
            var maxOrder = await _dbContext.FaqItems
                .MaxAsync(f => (int?)f.DisplayOrder, cancellationToken) ?? 0;
            order = maxOrder + 1;
        }

        var faqItem = new FaqItem
        {
            Id = Guid.NewGuid(),
            DisplayOrder = order,
            IsPublished = isPublished,
            CreatedAt = _dateTimeProvider.UtcNow,
            Translations = new List<FaqItemTranslation>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "ar",
                    Question = arQuestion,
                    Answer = arAnswer
                },
                new()
                {
                    Id = Guid.NewGuid(),
                    LanguageCode = "en",
                    Question = enQuestion,
                    Answer = enAnswer
                }
            }
        };

        _dbContext.FaqItems.Add(faqItem);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created new FAQ item {Id}", faqItem.Id);

        return Result<FaqItemDto>.Success(MapToDto(faqItem));
    }

    public async Task<Result<FaqItemDto>> UpdateAsync(
        Guid id,
        int displayOrder,
        bool isPublished,
        IReadOnlyList<FaqItemTranslationDto> translations,
        CancellationToken cancellationToken = default)
    {
        var faqItem = await _dbContext.FaqItems
            .Include(f => f.Translations)
            .FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

        if (faqItem is null)
        {
            return Result<FaqItemDto>.Failure(
                Error.NotFound("FaqItem.NotFound", $"FAQ item with ID '{id}' was not found."));
        }

        var arTrans = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));

        if (arTrans is null || string.IsNullOrWhiteSpace(arTrans.Question) || string.IsNullOrWhiteSpace(arTrans.Answer))
        {
            return Result<FaqItemDto>.Failure(
                Error.Validation("FaqItem.ArabicRequired", "Arabic translation ('ar') is required with non-empty question and answer."));
        }

        var arQuestion = arTrans.Question.Trim();
        var arAnswer = arTrans.Answer.Trim();

        var enTrans = translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));

        var enQuestion = !string.IsNullOrWhiteSpace(enTrans?.Question)
            ? enTrans.Question.Trim()
            : arQuestion;

        var enAnswer = !string.IsNullOrWhiteSpace(enTrans?.Answer)
            ? enTrans.Answer.Trim()
            : arAnswer;

        faqItem.DisplayOrder = displayOrder;
        faqItem.IsPublished = isPublished;

        // Update or add Arabic translation
        var existingAr = faqItem.Translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "ar", StringComparison.OrdinalIgnoreCase));
        if (existingAr is not null)
        {
            existingAr.Question = arQuestion;
            existingAr.Answer = arAnswer;
        }
        else
        {
            faqItem.Translations.Add(new FaqItemTranslation
            {
                Id = Guid.NewGuid(),
                FaqItemId = faqItem.Id,
                LanguageCode = "ar",
                Question = arQuestion,
                Answer = arAnswer
            });
        }

        // Update or add English translation
        var existingEn = faqItem.Translations
            .FirstOrDefault(t => string.Equals(t.LanguageCode, "en", StringComparison.OrdinalIgnoreCase));
        if (existingEn is not null)
        {
            existingEn.Question = enQuestion;
            existingEn.Answer = enAnswer;
        }
        else
        {
            faqItem.Translations.Add(new FaqItemTranslation
            {
                Id = Guid.NewGuid(),
                FaqItemId = faqItem.Id,
                LanguageCode = "en",
                Question = enQuestion,
                Answer = enAnswer
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Updated FAQ item {Id}", faqItem.Id);

        return Result<FaqItemDto>.Success(MapToDto(faqItem));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var faqItem = await _dbContext.FaqItems
            .FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

        if (faqItem is null)
        {
            return Result.Failure(
                Error.NotFound("FaqItem.NotFound", $"FAQ item with ID '{id}' was not found."));
        }

        _dbContext.FaqItems.Remove(faqItem);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Deleted FAQ item {Id}", id);

        return Result.Success();
    }

    private static FaqItemDto MapToDto(FaqItem item, string? language = null)
    {
        var translation = !string.IsNullOrWhiteSpace(language)
            ? item.Translations.GetTranslation(language)
            : item.Translations.GetTranslation("ar") ?? item.Translations.FirstOrDefault();

        var question = translation?.Question ?? string.Empty;
        var answer = translation?.Answer ?? string.Empty;

        var translationDtos = item.Translations
            .Select(t => new FaqItemTranslationDto(t.LanguageCode, t.Question, t.Answer))
            .ToList();

        return new FaqItemDto(
            item.Id,
            question,
            answer,
            item.DisplayOrder,
            item.IsPublished,
            item.CreatedAt,
            translationDtos);
    }
}
