using Eleven.Application.Admin.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IAdminUserService
{
    Task<Result<PagedResult<AdminUserDto>>> GetUsersAsync(
        int page,
        int pageSize,
        string? search,
        string? role,
        bool? isActive,
        CancellationToken cancellationToken = default);

    Task<Result<AdminUserDetailDto>> GetUserByIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<Result<AdminUserDetailDto>> CreateUserAsync(
        string email,
        string password,
        string firstName,
        string lastName,
        string? phone,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default);

    Task<Result<AdminUserDetailDto>> UpdateUserAsync(
        Guid userId,
        string firstName,
        string lastName,
        string? phone,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<Result> ToggleUserStatusAsync(
        Guid userId,
        bool isActive,
        CancellationToken cancellationToken = default);

    Task<Result> UpdateUserRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default);
}

