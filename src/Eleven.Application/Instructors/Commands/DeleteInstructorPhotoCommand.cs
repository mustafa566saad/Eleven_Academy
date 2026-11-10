using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Instructors.Commands;

public record DeleteInstructorPhotoCommand(Guid Id) : ICommand<bool>;

public class DeleteInstructorPhotoCommandValidator : AbstractValidator<DeleteInstructorPhotoCommand>
{
    public DeleteInstructorPhotoCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Instructor ID is required.");
    }
}

public class DeleteInstructorPhotoCommandHandler : ICommandHandler<DeleteInstructorPhotoCommand, bool>
{
    private readonly IInstructorService _instructorService;

    public DeleteInstructorPhotoCommandHandler(IInstructorService instructorService)
    {
        _instructorService = instructorService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteInstructorPhotoCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _instructorService.DeletePhotoAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}
