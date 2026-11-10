using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Courses.Commands;

public record AssignCourseInstructorsCommand(
    Guid CourseId,
    IReadOnlyList<Guid> InstructorIds) : ICommand<IReadOnlyList<CourseInstructorDto>>;

public class AssignCourseInstructorsCommandValidator : AbstractValidator<AssignCourseInstructorsCommand>
{
    public AssignCourseInstructorsCommandValidator()
    {
        RuleFor(x => x.CourseId)
            .NotEmpty().WithMessage("Course ID is required.");

        RuleFor(x => x.InstructorIds)
            .NotNull().WithMessage("Instructor IDs collection is required.")
            .Must(ids => ids == null || ids.Distinct().Count() == ids.Count)
            .WithMessage("Duplicate instructor IDs are not permitted.");
    }
}

public class AssignCourseInstructorsCommandHandler : ICommandHandler<AssignCourseInstructorsCommand, IReadOnlyList<CourseInstructorDto>>
{
    private readonly ICourseInstructorService _courseInstructorService;

    public AssignCourseInstructorsCommandHandler(ICourseInstructorService courseInstructorService)
    {
        _courseInstructorService = courseInstructorService;
    }

    public Task<Result<IReadOnlyList<CourseInstructorDto>>> HandleAsync(
        AssignCourseInstructorsCommand command,
        CancellationToken cancellationToken = default)
    {
        return _courseInstructorService.AssignInstructorsAsync(
            command.CourseId,
            command.InstructorIds,
            cancellationToken);
    }
}

