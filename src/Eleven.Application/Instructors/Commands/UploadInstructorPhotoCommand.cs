using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Instructors.Commands;

public record UploadInstructorPhotoCommand(
    Guid Id,
    Stream Stream,
    string FileName,
    string ContentType) : ICommand<AdminInstructorDto>;

public class UploadInstructorPhotoCommandValidator : AbstractValidator<UploadInstructorPhotoCommand>
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp"
    };

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp"
    };

    public UploadInstructorPhotoCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Instructor ID is required.");

        RuleFor(x => x.FileName)
            .NotEmpty().WithMessage("File name is required.")
            .Must(HaveValidImageExtension)
            .WithMessage("Only image files (.jpg, .jpeg, .png, .webp) are allowed. SVG and non-images are strictly prohibited.");

        RuleFor(x => x.ContentType)
            .NotEmpty().WithMessage("Content type is required.")
            .Must(HaveValidImageContentType)
            .WithMessage("Only image content types (image/jpeg, image/png, image/webp) are allowed.");

        RuleFor(x => x.Stream)
            .NotNull().WithMessage("File stream is required.")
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

public class UploadInstructorPhotoCommandHandler : ICommandHandler<UploadInstructorPhotoCommand, AdminInstructorDto>
{
    private readonly IInstructorService _instructorService;

    public UploadInstructorPhotoCommandHandler(IInstructorService instructorService)
    {
        _instructorService = instructorService;
    }

    public Task<Result<AdminInstructorDto>> HandleAsync(UploadInstructorPhotoCommand command, CancellationToken cancellationToken = default)
    {
        return _instructorService.UploadPhotoAsync(
            command.Id,
            command.Stream,
            command.FileName,
            command.ContentType,
            cancellationToken);
    }
}
