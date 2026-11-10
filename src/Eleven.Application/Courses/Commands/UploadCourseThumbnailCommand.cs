using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Courses.Commands;

public record UploadCourseThumbnailCommand(
    Guid Id,
    Stream Stream,
    string FileName,
    string ContentType) : ICommand<AdminCourseDto>;

public class UploadCourseThumbnailCommandValidator : AbstractValidator<UploadCourseThumbnailCommand>
{
    public UploadCourseThumbnailCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Course ID is required.");

        RuleFor(x => x.Stream)
            .NotNull().WithMessage("File stream is required.");

        RuleFor(x => x.FileName)
            .NotEmpty().WithMessage("File name is required.");

        RuleFor(x => x.ContentType)
            .NotEmpty().WithMessage("Content type is required.");
    }
}

public class UploadCourseThumbnailCommandHandler : ICommandHandler<UploadCourseThumbnailCommand, AdminCourseDto>
{
    private readonly ICourseThumbnailService _thumbnailService;

    public UploadCourseThumbnailCommandHandler(ICourseThumbnailService thumbnailService)
    {
        _thumbnailService = thumbnailService;
    }

    public Task<Result<AdminCourseDto>> HandleAsync(
        UploadCourseThumbnailCommand command,
        CancellationToken cancellationToken = default)
    {
        return _thumbnailService.UploadThumbnailAsync(
            command.Id,
            command.Stream,
            command.FileName,
            command.ContentType,
            cancellationToken);
    }
}

