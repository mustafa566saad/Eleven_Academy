using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Courses.Commands;

public record ReorderCoursesCommand(IReadOnlyList<Guid> Ids) : ICommand<IReadOnlyList<AdminCourseDto>>;

public class ReorderCoursesCommandValidator : AbstractValidator<ReorderCoursesCommand>
{
    public ReorderCoursesCommandValidator()
    {
        RuleFor(x => x.Ids)
            .NotNull().WithMessage("List of IDs is required.")
            .NotEmpty().WithMessage("List of IDs cannot be empty.");
    }
}

public class ReorderCoursesCommandHandler : ICommandHandler<ReorderCoursesCommand, IReadOnlyList<AdminCourseDto>>
{
    private readonly ICourseOrderService _courseOrderService;

    public ReorderCoursesCommandHandler(ICourseOrderService courseOrderService)
    {
        _courseOrderService = courseOrderService;
    }

    public Task<Result<IReadOnlyList<AdminCourseDto>>> HandleAsync(
        ReorderCoursesCommand command,
        CancellationToken cancellationToken = default)
    {
        return _courseOrderService.ReorderAsync(command.Ids, cancellationToken);
    }
}
