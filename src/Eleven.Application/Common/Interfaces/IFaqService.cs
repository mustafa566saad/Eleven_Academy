using Eleven.Application.Faq.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IFaqService
{
    Task<IReadOnlyList<FaqItemDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FaqItemDto>> GetPublicAsync(string language, CancellationToken cancellationToken = default);
    Task<FaqItemDto?> GetByIdAsync(Guid id, string? language = null, CancellationToken cancellationToken = default);
    Task<Result<FaqItemDto>> CreateAsync(
        int? displayOrder,
        bool isPublished,
        IReadOnlyList<FaqItemTranslationDto> translations,
        CancellationToken cancellationToken = default);
    Task<Result<FaqItemDto>> UpdateAsync(
        Guid id,
        int displayOrder,
        bool isPublished,
        IReadOnlyList<FaqItemTranslationDto> translations,
        CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
