using Eleven.Application.Admin.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Infrastructure.Identity;
using Eleven.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Services;

public class AdminRoleService : IAdminRoleService
{
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly ElevenDbContext _dbContext;

    public AdminRoleService(
        RoleManager<ApplicationRole> roleManager,
        ElevenDbContext dbContext)
    {
        _roleManager = roleManager;
        _dbContext = dbContext;
    }

    public async Task<Result<IReadOnlyList<RoleDto>>> GetRolesAsync(CancellationToken cancellationToken = default)
    {
        var roles = await _roleManager.Roles.AsNoTracking().ToListAsync(cancellationToken);

        var rolePermissions = await _dbContext.RolePermissions
            .Join(_dbContext.Permissions, rp => rp.PermissionId, p => p.Id, (rp, p) => new { rp.RoleId, p.Code })
            .ToListAsync(cancellationToken);

        var userCounts = await _dbContext.UserRoles
            .GroupBy(ur => ur.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var dtos = roles.Select(r =>
        {
            var perms = rolePermissions
                .Where(rp => rp.RoleId == r.Id)
                .Select(rp => rp.Code)
                .ToList();

            var count = userCounts.FirstOrDefault(c => c.RoleId == r.Id)?.Count ?? 0;

            return new RoleDto(
                r.Id,
                r.Name ?? string.Empty,
                r.Description,
                r.IsSystem,
                count,
                perms);
        }).ToList();

        return Result<IReadOnlyList<RoleDto>>.Success(dtos);
    }

    public async Task<Result<RoleDto>> CreateRoleAsync(
        string name,
        string? description,
        IReadOnlyList<string> permissions,
        CancellationToken cancellationToken = default)
    {
        var roleName = name.Trim();
        if (await _roleManager.RoleExistsAsync(roleName))
        {
            return Result<RoleDto>.Failure(Error.Conflict("Roles.Exists", $"Role '{roleName}' already exists."));
        }

        var role = new ApplicationRole
        {
            Id = Guid.NewGuid(),
            Name = roleName,
            Description = description?.Trim(),
            IsSystem = false
        };

        var result = await _roleManager.CreateAsync(role);
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            return Result<RoleDto>.Failure(Error.Validation("Roles.CreateFailed", errors));
        }

        if (permissions.Count > 0)
        {
            var validPermissions = await _dbContext.Permissions
                .Where(p => permissions.Contains(p.Code))
                .ToListAsync(cancellationToken);

            foreach (var p in validPermissions)
            {
                _dbContext.RolePermissions.Add(new Domain.Entities.RolePermission
                {
                    RoleId = role.Id,
                    PermissionId = p.Id
                });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return await GetRoleByIdAsync(role.Id, cancellationToken);
    }

    public async Task<Result<RoleDto>> UpdateRoleAsync(
        Guid roleId,
        string? description,
        IReadOnlyList<string> permissions,
        CancellationToken cancellationToken = default)
    {
        var role = await _roleManager.FindByIdAsync(roleId.ToString());
        if (role is null)
        {
            return Result<RoleDto>.Failure(Error.NotFound("Roles.NotFound", "Role not found."));
        }

        var currentRolePermissions = await _dbContext.RolePermissions
            .Where(rp => rp.RoleId == role.Id)
            .ToListAsync(cancellationToken);

        var currentPermissionCodes = await _dbContext.RolePermissions
            .Where(rp => rp.RoleId == role.Id)
            .Join(_dbContext.Permissions, rp => rp.PermissionId, p => p.Id, (rp, p) => p.Code)
            .ToListAsync(cancellationToken);

        var permissionsChanged = !currentPermissionCodes.OrderBy(x => x).SequenceEqual(permissions.Distinct().OrderBy(x => x));
        if (role.IsSystem && permissionsChanged)
        {
            return Result<RoleDto>.Failure(
                Error.Validation("Roles.SystemRole", "System role permissions cannot be modified."));
        }

        role.Description = description?.Trim();
        await _roleManager.UpdateAsync(role);

        // Update permissions for custom roles
        _dbContext.RolePermissions.RemoveRange(currentRolePermissions);

        if (permissions.Count > 0)
        {
            var newPermissions = await _dbContext.Permissions
                .Where(p => permissions.Contains(p.Code))
                .ToListAsync(cancellationToken);

            foreach (var p in newPermissions)
            {
                _dbContext.RolePermissions.Add(new Domain.Entities.RolePermission
                {
                    RoleId = role.Id,
                    PermissionId = p.Id
                });
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (permissionsChanged)
        {
            var affectedUserIds = await _dbContext.UserRoles
                .Where(ur => ur.RoleId == role.Id)
                .Select(ur => ur.UserId)
                .Distinct()
                .ToListAsync(cancellationToken);

            if (affectedUserIds.Count > 0)
            {
                var now = DateTimeOffset.UtcNow;
                var activeTokens = await _dbContext.RefreshTokens
                    .Where(t => affectedUserIds.Contains(t.UserId) && t.RevokedAt == null)
                    .ToListAsync(cancellationToken);

                foreach (var t in activeTokens)
                {
                    t.RevokedAt = now;
                    t.RevokedByIp = "role-permissions-change";
                }

                var affectedUsers = await _dbContext.Users
                    .Where(u => affectedUserIds.Contains(u.Id))
                    .ToListAsync(cancellationToken);

                foreach (var u in affectedUsers)
                {
                    u.SecurityStamp = Guid.NewGuid().ToString("N");
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        return await GetRoleByIdAsync(role.Id, cancellationToken);
    }

    public async Task<Result> DeleteRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var role = await _roleManager.FindByIdAsync(roleId.ToString());
        if (role is null)
        {
            return Result.Failure(Error.NotFound("Roles.NotFound", "Role not found."));
        }

        if (role.IsSystem)
        {
            return Result.Failure(Error.Validation("Roles.SystemRole", "System roles cannot be deleted."));
        }

        var usersInRoleCount = await _dbContext.UserRoles.CountAsync(ur => ur.RoleId == role.Id, cancellationToken);
        if (usersInRoleCount > 0)
        {
            return Result.Failure(Error.Conflict(
                "Roles.HasAssignedUsers",
                $"Cannot delete role because it is currently assigned to {usersInRoleCount} user(s)."));
        }

        await _roleManager.DeleteAsync(role);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<PermissionDto>>> GetPermissionsAsync(CancellationToken cancellationToken = default)
    {
        var permissions = await _dbContext.Permissions
            .AsNoTracking()
            .OrderBy(p => p.Module)
            .ThenBy(p => p.Code)
            .Select(p => new PermissionDto(p.Id, p.Code, p.Description, p.Module))
            .ToListAsync(cancellationToken);

        return Result<IReadOnlyList<PermissionDto>>.Success(permissions);
    }

    private async Task<Result<RoleDto>> GetRoleByIdAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var role = await _roleManager.FindByIdAsync(roleId.ToString());
        if (role is null)
        {
            return Result<RoleDto>.Failure(Error.NotFound("Roles.NotFound", "Role not found."));
        }

        var perms = await _dbContext.RolePermissions
            .Where(rp => rp.RoleId == role.Id)
            .Join(_dbContext.Permissions, rp => rp.PermissionId, p => p.Id, (rp, p) => p.Code)
            .ToListAsync(cancellationToken);

        var count = await _dbContext.UserRoles.CountAsync(ur => ur.RoleId == role.Id, cancellationToken);

        return Result<RoleDto>.Success(new RoleDto(
            role.Id,
            role.Name ?? string.Empty,
            role.Description,
            role.IsSystem,
            count,
            perms));
    }
}

