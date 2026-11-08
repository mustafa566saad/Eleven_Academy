using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Gallery.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Gallery.Queries;

public record GetGalleryItemsQuery : IQuery<IReadOnlyList<GalleryDto>>;

public class GetGalleryItemsQueryHandler : IQueryHandler<GetGalleryItemsQuery, IReadOnlyList<GalleryDto>>
{
    private readonly IGalleryService _galleryService;

    public GetGalleryItemsQueryHandler(IGalleryService galleryService)
    {
        _galleryService = galleryService;
    }

    public async Task<Result<IReadOnlyList<GalleryDto>>> HandleAsync(GetGalleryItemsQuery query, CancellationToken cancellationToken = default)
    {
        var items = await _galleryService.GetAllAsync(cancellationToken);
        return Result<IReadOnlyList<GalleryDto>>.Success(items);
    }
}
