using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Gallery.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Gallery.Commands;

public record ReorderGalleryCommand(IReadOnlyList<Guid> OrderedIds) : ICommand<IReadOnlyList<GalleryDto>>;

public class ReorderGalleryCommandValidator : AbstractValidator<ReorderGalleryCommand>
{
    public ReorderGalleryCommandValidator()
    {
        RuleFor(x => x.OrderedIds)
            .NotNull().WithMessage("Ordered IDs list cannot be null.")
            .NotEmpty().WithMessage("Ordered IDs list cannot be empty.")
            .Must(ids => ids == null || ids.Distinct().Count() == ids.Count)
            .WithMessage("Ordered IDs list cannot contain duplicate IDs.");
    }
}

public class ReorderGalleryCommandHandler : ICommandHandler<ReorderGalleryCommand, IReadOnlyList<GalleryDto>>
{
    private readonly IGalleryService _galleryService;

    public ReorderGalleryCommandHandler(IGalleryService galleryService)
    {
        _galleryService = galleryService;
    }

    public Task<Result<IReadOnlyList<GalleryDto>>> HandleAsync(ReorderGalleryCommand command, CancellationToken cancellationToken = default)
    {
        return _galleryService.ReorderAsync(command.OrderedIds, cancellationToken);
    }
}
