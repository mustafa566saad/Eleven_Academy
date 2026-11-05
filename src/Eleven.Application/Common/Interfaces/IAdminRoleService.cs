using Eleven.Application.Admin.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IAdminRoleService
{
    Task<Result<IReadOnlyList<RoleDto>>> GetRolesAsync(CancellationToken cancellationToken = default);

    Task<Result<RoleDto>> CreateRoleAsync(
        string name,
        string? description,
        IReadOnlyList<string> permissions,
        CancellationToken cancellationToken = default);

    Task<Result<RoleDto>> UpdateRoleAsync(
        Guid roleId,
        string? description,
        IReadOnlyList<string> permissions,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<PermissionDto>>> GetPermissionsAsync(CancellationToken cancellationToken = default);
}

