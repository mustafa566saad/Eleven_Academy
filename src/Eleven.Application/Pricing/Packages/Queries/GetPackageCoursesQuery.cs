using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Pricing.Packages.Queries;

public record GetPackageCoursesQuery(Guid PackageId) : IQuery<IReadOnlyList<PackageCourseDto>>;

public class GetPackageCoursesQueryHandler(IPackageCourseService packageCourseService)
    : IQueryHandler<GetPackageCoursesQuery, IReadOnlyList<PackageCourseDto>>
{
    public Task<Result<IReadOnlyList<PackageCourseDto>>> HandleAsync(
        GetPackageCoursesQuery query,
        CancellationToken cancellationToken = default)
    {
        return packageCourseService.GetCoursesAsync(query.PackageId, cancellationToken);
    }
}
