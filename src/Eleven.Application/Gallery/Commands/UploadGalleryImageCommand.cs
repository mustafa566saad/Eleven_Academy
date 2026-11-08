using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Gallery.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Gallery.Commands;

public record UploadGalleryImageCommand(
    Stream ContentStream,
    string FileName,
    string ContentType) : ICommand<GalleryDto>;

public class UploadGalleryImageCommandValidator : AbstractValidator<UploadGalleryImageCommand>
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".webp", ".svg"
    };

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/gif", "image/webp", "image/svg+xml"
    };

    public UploadGalleryImageCommandValidator()
    {
        RuleFor(x => x.FileName)
            .NotEmpty().WithMessage("File name is required.")
            .Must(HaveValidImageExtension)
            .WithMessage("Only image files (.jpg, .jpeg, .png, .gif, .webp, .svg) are allowed.");

        RuleFor(x => x.ContentType)
            .NotEmpty().WithMessage("Content type is required.")
            .Must(HaveValidImageContentType)
            .WithMessage("Only image content types (image/jpeg, image/png, image/gif, image/webp, image/svg+xml) are allowed.");

        RuleFor(x => x.ContentStream)
            .NotNull().WithMessage("File content stream is required.")
            .Must(s => s is null || !s.CanSeek || s.Length > 0)
            .WithMessage("File cannot be empty.");
    }

    private static bool HaveValidImageExtension(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        var ext = Path.GetExtension(fileName);
        return !string.IsNullOrWhiteSpace(ext) && AllowedExtensions.Contains(ext);
    }

    private static bool HaveValidImageContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return false;
        return AllowedContentTypes.Contains(contentType);
    }
}

public class UploadGalleryImageCommandHandler : ICommandHandler<UploadGalleryImageCommand, GalleryDto>
{
    private readonly IGalleryService _galleryService;

    public UploadGalleryImageCommandHandler(IGalleryService galleryService)
    {
        _galleryService = galleryService;
    }

    public Task<Result<GalleryDto>> HandleAsync(UploadGalleryImageCommand command, CancellationToken cancellationToken = default)
    {
        return _galleryService.UploadAsync(command.ContentStream, command.FileName, command.ContentType, cancellationToken);
    }
}
