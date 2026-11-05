using Eleven.Application.Admin.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Admin.Roles.Queries;

public record GetRolesQuery : IQuery<IReadOnlyList<RoleDto>>;

public class GetRolesQueryHandler : IQueryHandler<GetRolesQuery, IReadOnlyList<RoleDto>>
{
    private readonly IAdminRoleService _adminRoleService;

    public GetRolesQueryHandler(IAdminRoleService adminRoleService)
    {
        _adminRoleService = adminRoleService;
    }

    public Task<Result<IReadOnlyList<RoleDto>>> HandleAsync(GetRolesQuery query, CancellationToken cancellationToken = default)
    {
        return _adminRoleService.GetRolesAsync(cancellationToken);
    }
}

public record GetPermissionsQuery : IQuery<IReadOnlyList<PermissionDto>>;

public class GetPermissionsQueryHandler : IQueryHandler<GetPermissionsQuery, IReadOnlyList<PermissionDto>>
{
    private readonly IAdminRoleService _adminRoleService;

    public GetPermissionsQueryHandler(IAdminRoleService adminRoleService)
    {
        _adminRoleService = adminRoleService;
    }

    public Task<Result<IReadOnlyList<PermissionDto>>> HandleAsync(GetPermissionsQuery query, CancellationToken cancellationToken = default)
    {
        return _adminRoleService.GetPermissionsAsync(cancellationToken);
    }
}
