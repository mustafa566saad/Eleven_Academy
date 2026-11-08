using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Gallery.Commands;

public record DeleteGalleryItemCommand(Guid Id) : ICommand<bool>;

public class DeleteGalleryItemCommandHandler : ICommandHandler<DeleteGalleryItemCommand, bool>
{
    private readonly IGalleryService _galleryService;

    public DeleteGalleryItemCommandHandler(IGalleryService galleryService)
    {
        _galleryService = galleryService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteGalleryItemCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _galleryService.DeleteAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}
