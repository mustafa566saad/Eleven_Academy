using System.Data;
using Eleven.Application.Admin.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Eleven.Infrastructure.Services;

public class AdminUserService : IAdminUserService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly ElevenDbContext _dbContext;
    private readonly IMemoryCache _memoryCache;
    private readonly ICurrentUserService _currentUserService;

    public AdminUserService(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        ElevenDbContext dbContext,
        IMemoryCache memoryCache,
        ICurrentUserService currentUserService)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _dbContext = dbContext;
        _memoryCache = memoryCache;
        _currentUserService = currentUserService;
    }

    private bool IsCallerRestrictedFromSuperAdmin() =>
        _currentUserService.IsAuthenticated
        && !_currentUserService.Roles.Contains(Roles.SuperAdmin, StringComparer.OrdinalIgnoreCase);

    private async Task<bool> ContainsPrivilegedRoleAsync(
        IEnumerable<string> roles,
        CancellationToken cancellationToken)
    {
        var roleList = roles
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim())
            .ToList();

        if (roleList.Any(r => string.Equals(r, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var normalizedNames = roleList.Select(r => r.ToUpperInvariant()).ToList();
        if (normalizedNames.Count == 0)
        {
            return false;
        }

        return await _dbContext.Roles
            .AsNoTracking()
            .Where(r => r.NormalizedName != null && normalizedNames.Contains(r.NormalizedName))
            .Join(_dbContext.RolePermissions, r => r.Id, rp => rp.RoleId, (r, rp) => rp.PermissionId)
            .Join(_dbContext.Permissions, pid => pid, p => p.Id, (pid, p) => p.Code)
            .AnyAsync(code => code == Permissions.RolesManage, cancellationToken);
    }

    public async Task<Result<PagedResult<AdminUserDto>>> GetUsersAsync(
        int page,
        int pageSize,
        string? search,
        string? role,
        bool? isActive,
        CancellationToken cancellationToken = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 10;
        if (pageSize > 100) pageSize = 100;

        var query = _dbContext.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(u =>
                u.FirstName.Contains(s) ||
                u.LastName.Contains(s) ||
                (u.Email != null && u.Email.Contains(s)) ||
                (u.Phone != null && u.Phone.Contains(s)));
        }

        if (isActive.HasValue)
        {
            query = query.Where(u => u.IsActive == isActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            var roleEntity = await _roleManager.FindByNameAsync(role.Trim());
            if (roleEntity != null)
            {
                var userIdsInRole = _dbContext.UserRoles
                    .Where(ur => ur.RoleId == roleEntity.Id)
                    .Select(ur => ur.UserId);

                query = query.Where(u => userIdsInRole.Contains(u.Id));
            }
            else
            {
                // Non-existent role returns empty page
                return Result<PagedResult<AdminUserDto>>.Success(
                    new PagedResult<AdminUserDto>([], page, pageSize, 0));
            }
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var userIds = users.Select(u => u.Id).ToList();

        var userRolesMap = await _dbContext.UserRoles
            .Where(ur => userIds.Contains(ur.UserId))
            .Join(_dbContext.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, RoleName = r.Name! })
            .ToListAsync(cancellationToken);

        var dtos = users.Select(u =>
        {
            var roles = userRolesMap
                .Where(r => r.UserId == u.Id)
                .Select(r => r.RoleName)
                .ToList();

            return new AdminUserDto(
                u.Id,
                u.Email ?? string.Empty,
                u.FirstName,
                u.LastName,
                u.Phone,
                u.IsActive,
                roles,
                u.CreatedAt);
        }).ToList();

        return Result<PagedResult<AdminUserDto>>.Success(
            new PagedResult<AdminUserDto>(dtos, page, pageSize, totalCount));
    }

    public async Task<Result<AdminUserDetailDto>> GetUserByIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return Result<AdminUserDetailDto>.Failure(Error.NotFound("Users.NotFound", "User not found."));
        }

        var roles = await _dbContext.UserRoles
            .Where(ur => ur.UserId == user.Id)
            .Join(_dbContext.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!)
            .ToListAsync(cancellationToken);

        var permissions = await _dbContext.UserRoles
            .Where(ur => ur.UserId == user.Id)
            .Join(_dbContext.RolePermissions, ur => ur.RoleId, rp => rp.RoleId, (ur, rp) => rp.PermissionId)
            .Join(_dbContext.Permissions, pid => pid, p => p.Id, (pid, p) => p.Code)
            .Distinct()
            .ToListAsync(cancellationToken);

        var dto = new AdminUserDetailDto(
            user.Id,
            user.Email ?? string.Empty,
            user.FirstName,
            user.LastName,
            user.Phone,
            user.IsActive,
            user.TimeZone,
            user.PreferredLanguage,
            roles,
            permissions,
            user.CreatedAt);

        return Result<AdminUserDetailDto>.Success(dto);
    }

    public async Task<Result<AdminUserDetailDto>> CreateUserAsync(
        string email,
        string password,
        string firstName,
        string lastName,
        string? phone,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default)
    {
        var existingUser = await _userManager.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            return Result<AdminUserDetailDto>.Failure(
                Error.Conflict("Users.EmailExists", "A user with this email address already exists."));
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FirstName = firstName.Trim(),
            LastName = lastName.Trim(),
            Phone = phone?.Trim(),
            PhoneNumber = phone?.Trim(),
            EmailConfirmed = true,
            IsActive = true
        };

        if (IsCallerRestrictedFromSuperAdmin() && await ContainsPrivilegedRoleAsync(roles, cancellationToken))
        {
            return Result<AdminUserDetailDto>.Failure(Error.Forbidden(
                "Users.ForbiddenRoleAssignment",
                "Only a SuperAdmin can assign the SuperAdmin role or roles with roles.manage."));
        }

        var createResult = await _userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
            return Result<AdminUserDetailDto>.Failure(Error.Validation("Users.CreateFailed", errors));
        }

        foreach (var role in roles)
        {
            if (await _roleManager.RoleExistsAsync(role))
            {
                await _userManager.AddToRoleAsync(user, role);
            }
        }

        return await GetUserByIdAsync(user.Id, cancellationToken);
    }

    public async Task<Result<AdminUserDetailDto>> UpdateUserAsync(
        Guid userId,
        string firstName,
        string lastName,
        string? phone,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Result<AdminUserDetailDto>.Failure(Error.NotFound("Users.NotFound", "User not found."));
        }

        if (IsCallerRestrictedFromSuperAdmin() && await _userManager.IsInRoleAsync(user, Roles.SuperAdmin))
        {
            return Result<AdminUserDetailDto>.Failure(Error.Forbidden(
                "Users.SuperAdminProtected",
                "Only a SuperAdmin can modify a SuperAdmin account."));
        }

        user.FirstName = firstName.Trim();
        user.LastName = lastName.Trim();
        user.Phone = phone?.Trim();
        user.PhoneNumber = phone?.Trim();

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            var errors = string.Join("; ", updateResult.Errors.Select(e => e.Description));
            return Result<AdminUserDetailDto>.Failure(Error.Validation("Users.UpdateFailed", errors));
        }

        return await GetUserByIdAsync(user.Id, cancellationToken);
    }

    public async Task<Result> DeleteUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = _dbContext.Database.IsRelational()
                ? await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
                : null;

            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user is null)
            {
                return Result.Failure(Error.NotFound("Users.NotFound", "User not found."));
            }

            // Super-admin lockout prevention: cannot delete the last active SuperAdmin
            if (await _userManager.IsInRoleAsync(user, Roles.SuperAdmin))
            {
                if (IsCallerRestrictedFromSuperAdmin())
                {
                    return Result.Failure(Error.Forbidden(
                        "Users.SuperAdminProtected",
                        "Only a SuperAdmin can delete a SuperAdmin account."));
                }

                var activeSuperAdminCount = await GetActiveSuperAdminCountAsync();
                if (activeSuperAdminCount <= 1)
                {
                    return Result.Failure(Error.Validation(
                        "Auth.SuperAdminLockout", "Cannot delete the last active SuperAdmin."));
                }
            }

            // Soft delete
            user.IsDeleted = true;
            user.DeletedAt = DateTimeOffset.UtcNow;
            user.IsActive = false;

            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                var errors = string.Join("; ", updateResult.Errors.Select(e => e.Description));
                return Result.Failure(Error.Validation("Users.DeleteFailed", errors));
            }

            await RevokeAllUserTokensAsync(user.Id, "admin-delete", cancellationToken);
            _memoryCache.Remove($"user_active:{user.Id}");

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result.Success();
        });
    }

    public async Task<Result> ToggleUserStatusAsync(
        Guid userId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = _dbContext.Database.IsRelational()
                ? await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
                : null;

            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user is null)
            {
                return Result.Failure(Error.NotFound("Users.NotFound", "User not found."));
            }

            // Super-admin lockout prevention: cannot deactivate the last active SuperAdmin
            if (await _userManager.IsInRoleAsync(user, Roles.SuperAdmin))
            {
                if (IsCallerRestrictedFromSuperAdmin())
                {
                    return Result.Failure(Error.Forbidden(
                        "Users.SuperAdminProtected",
                        "Only a SuperAdmin can change the status of a SuperAdmin account."));
                }

                if (!isActive)
                {
                    var activeSuperAdminCount = await GetActiveSuperAdminCountAsync();
                    if (activeSuperAdminCount <= 1)
                    {
                        return Result.Failure(Error.Validation(
                            "Auth.SuperAdminLockout", "Cannot deactivate the last active SuperAdmin."));
                    }
                }
            }

            user.IsActive = isActive;
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                var errors = string.Join("; ", updateResult.Errors.Select(e => e.Description));
                return Result.Failure(Error.Validation("Users.UpdateFailed", errors));
            }

            if (!isActive)
            {
                await RevokeAllUserTokensAsync(user.Id, "admin-deactivate", cancellationToken);
            }

            _memoryCache.Remove($"user_active:{user.Id}");

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result.Success();
        });
    }

    public async Task<Result> UpdateUserRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken = default)
    {
        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = _dbContext.Database.IsRelational()
                ? await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
                : null;

            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user is null)
            {
                return Result.Failure(Error.NotFound("Users.NotFound", "User not found."));
            }

            // Super-admin lockout prevention: cannot remove SuperAdmin role from last active SuperAdmin
            var currentlySuperAdmin = await _userManager.IsInRoleAsync(user, Roles.SuperAdmin);
            var willBeSuperAdmin = roles.Contains(Roles.SuperAdmin, StringComparer.OrdinalIgnoreCase);

            if (IsCallerRestrictedFromSuperAdmin()
                && (currentlySuperAdmin || await ContainsPrivilegedRoleAsync(roles, cancellationToken)))
            {
                return Result.Failure(Error.Forbidden(
                    "Users.ForbiddenRoleAssignment",
                    "Only a SuperAdmin can modify SuperAdmin accounts or assign privileged roles."));
            }

            if (currentlySuperAdmin && !willBeSuperAdmin)
            {
                var activeSuperAdminCount = await GetActiveSuperAdminCountAsync();
                if (activeSuperAdminCount <= 1)
                {
                    return Result.Failure(Error.Validation(
                        "Auth.SuperAdminLockout", "Cannot remove the SuperAdmin role from the last active SuperAdmin."));
                }
            }

            var currentRoles = await _userManager.GetRolesAsync(user);
            await _userManager.RemoveFromRolesAsync(user, currentRoles);

            var validRoles = new List<string>();
            foreach (var r in roles)
            {
                if (await _roleManager.RoleExistsAsync(r))
                {
                    validRoles.Add(r);
                }
            }
            await _userManager.AddToRolesAsync(user, validRoles);

            // Security best practice: Rotate SecurityStamp, revoke active refresh tokens, and invalidate cache
            await _userManager.UpdateSecurityStampAsync(user);
            await RevokeAllUserTokensAsync(user.Id, "role-change", cancellationToken);
            _memoryCache.Remove($"user_active:{user.Id}");

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result.Success();
        });
    }

    private async Task RevokeAllUserTokensAsync(Guid userId, string reason, CancellationToken cancellationToken)
    {
        var activeTokens = await _dbContext.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        foreach (var t in activeTokens)
        {
            t.RevokedAt = now;
            t.RevokedByIp = reason;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<int> GetActiveSuperAdminCountAsync()
    {
        var superAdminRole = await _roleManager.FindByNameAsync(Roles.SuperAdmin);
        if (superAdminRole is null) return 0;

        return await _dbContext.UserRoles
            .Where(ur => ur.RoleId == superAdminRole.Id)
            .Join(_dbContext.Users, ur => ur.UserId, u => u.Id, (ur, u) => u)
            .CountAsync(u => u.IsActive && !u.IsDeleted);
    }
}

