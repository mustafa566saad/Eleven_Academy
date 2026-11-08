using Eleven.Application.Gallery.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IGalleryService
{
    Task<IReadOnlyList<GalleryDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<GalleryDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Result<GalleryDto>> UploadAsync(Stream stream, string fileName, string contentType, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<GalleryDto>>> ReorderAsync(IReadOnlyList<Guid> orderedIds, CancellationToken cancellationToken = default);
}
