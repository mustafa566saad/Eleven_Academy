using Eleven.Application.Testimonials.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface ITestimonialService
{
    Task<IReadOnlyList<TestimonialDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TestimonialDto>> GetPublicAsync(string language, CancellationToken cancellationToken = default);
    Task<TestimonialDto?> GetByIdAsync(Guid id, string? language = null, CancellationToken cancellationToken = default);
    Task<Result<TestimonialDto>> CreateAsync(
        string authorName,
        string? photoStorageKey,
        int? displayOrder,
        bool isPublished,
        IReadOnlyList<TestimonialTranslationDto> translations,
        CancellationToken cancellationToken = default);
    Task<Result<TestimonialDto>> UpdateAsync(
        Guid id,
        string authorName,
        string? photoStorageKey,
        int displayOrder,
        bool isPublished,
        IReadOnlyList<TestimonialTranslationDto> translations,
        CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
