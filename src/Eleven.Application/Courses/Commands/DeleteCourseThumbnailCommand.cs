using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Courses.Commands;

public record DeleteCourseThumbnailCommand(Guid Id) : ICommand<bool>;

public class DeleteCourseThumbnailCommandValidator : AbstractValidator<DeleteCourseThumbnailCommand>
{
    public DeleteCourseThumbnailCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Course ID is required.");
    }
}

public class DeleteCourseThumbnailCommandHandler : ICommandHandler<DeleteCourseThumbnailCommand, bool>
{
    private readonly ICourseThumbnailService _thumbnailService;

    public DeleteCourseThumbnailCommandHandler(ICourseThumbnailService thumbnailService)
    {
        _thumbnailService = thumbnailService;
    }

    public async Task<Result<bool>> HandleAsync(
        DeleteCourseThumbnailCommand command,
        CancellationToken cancellationToken = default)
    {
        var result = await _thumbnailService.DeleteThumbnailAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result.Success(true);
    }
}

