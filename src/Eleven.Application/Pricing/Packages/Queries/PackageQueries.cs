using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Pricing.Packages.Queries;

public record GetAdminPackagesQuery(
    bool? IsActive = null,
    int Page = 1,
    int PageSize = 10) : IQuery<PagedResult<AdminPackageDto>>;

public class GetAdminPackagesQueryHandler(IPackageService packageService)
    : IQueryHandler<GetAdminPackagesQuery, PagedResult<AdminPackageDto>>
{
    public Task<Result<PagedResult<AdminPackageDto>>> HandleAsync(
        GetAdminPackagesQuery query,
        CancellationToken cancellationToken = default)
    {
        return packageService.GetAdminPackagesAsync(
            query.IsActive,
            query.Page,
            query.PageSize,
            cancellationToken);
    }
}

public record GetAdminPackageByIdQuery(Guid Id) : IQuery<AdminPackageDto>;

public class GetAdminPackageByIdQueryHandler(IPackageService packageService)
    : IQueryHandler<GetAdminPackageByIdQuery, AdminPackageDto>
{
    public Task<Result<AdminPackageDto>> HandleAsync(
        GetAdminPackageByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        return packageService.GetByIdAsync(query.Id, cancellationToken);
    }
}
