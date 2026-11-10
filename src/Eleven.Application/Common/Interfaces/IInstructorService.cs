using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

/// <summary>
/// Service interface governing instructor catalog operations.
/// </summary>
public interface IInstructorService
{
    Task<Result<PagedResult<AdminInstructorDto>>> GetAdminInstructorsAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<AdminInstructorDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AdminInstructorDto>> CreateAsync(
        Guid? userId,
        int? displayOrder,
        bool isActive,
        IReadOnlyList<InstructorTranslationDto> translations,
        CancellationToken cancellationToken = default);

    Task<Result<AdminInstructorDto>> UpdateAsync(
        Guid id,
        Guid? userId,
        int displayOrder,
        bool isActive,
        IReadOnlyList<InstructorTranslationDto> translations,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<AdminInstructorDto>>> ReorderAsync(
        IReadOnlyList<Guid> orderedIds,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResult<InstructorDto>>> GetPublicInstructorsAsync(
        string language,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<AdminInstructorDto>> UploadPhotoAsync(
        Guid id,
        Stream stream,
        string fileName,
        string contentType,
        CancellationToken cancellationToken = default);

    Task<Result> DeletePhotoAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
