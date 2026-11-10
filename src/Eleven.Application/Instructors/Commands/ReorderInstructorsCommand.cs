using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Instructors.Commands;

public record ReorderInstructorsCommand(IReadOnlyList<Guid> Ids) : ICommand<IReadOnlyList<AdminInstructorDto>>;

public class ReorderInstructorsCommandValidator : AbstractValidator<ReorderInstructorsCommand>
{
    public ReorderInstructorsCommandValidator()
    {
        RuleFor(x => x.Ids)
            .NotNull().WithMessage("List of IDs is required.")
            .NotEmpty().WithMessage("List of IDs cannot be empty.");
    }
}

public class ReorderInstructorsCommandHandler : ICommandHandler<ReorderInstructorsCommand, IReadOnlyList<AdminInstructorDto>>
{
    private readonly IInstructorService _instructorService;

    public ReorderInstructorsCommandHandler(IInstructorService instructorService)
    {
        _instructorService = instructorService;
    }

    public Task<Result<IReadOnlyList<AdminInstructorDto>>> HandleAsync(ReorderInstructorsCommand command, CancellationToken cancellationToken = default)
    {
        return _instructorService.ReorderAsync(command.Ids, cancellationToken);
    }
}
