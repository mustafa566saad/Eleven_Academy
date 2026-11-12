using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Pricing.Packages.Commands;

public record AssignPackageCoursesCommand(
    Guid PackageId,
    IReadOnlyList<Guid> CourseIds) : ICommand<IReadOnlyList<PackageCourseDto>>;

public class AssignPackageCoursesCommandValidator : AbstractValidator<AssignPackageCoursesCommand>
{
    public AssignPackageCoursesCommandValidator()
    {
        RuleFor(x => x.PackageId)
            .NotEmpty().WithMessage("Package ID is required.");

        RuleFor(x => x.CourseIds)
            .NotNull().WithMessage("Course IDs collection is required.")
            .Must(ids => ids is not null && ids.Count >= 1).WithMessage("At least one course is required in a package.")
            .Must(ids => ids is null || ids.Distinct().Count() == ids.Count).WithMessage("Duplicate course IDs are not allowed in a package.");
    }
}

public class AssignPackageCoursesCommandHandler(IPackageCourseService packageCourseService)
    : ICommandHandler<AssignPackageCoursesCommand, IReadOnlyList<PackageCourseDto>>
{
    public Task<Result<IReadOnlyList<PackageCourseDto>>> HandleAsync(
        AssignPackageCoursesCommand command,
        CancellationToken cancellationToken = default)
    {
        return packageCourseService.AssignCoursesAsync(
            command.PackageId,
            command.CourseIds,
            cancellationToken);
    }
}
