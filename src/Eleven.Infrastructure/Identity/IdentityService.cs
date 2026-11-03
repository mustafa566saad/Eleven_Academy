using Eleven.Application.Common.Interfaces;
using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Identity;

public class IdentityService : IIdentityService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly ITokenService _tokenService;
    private readonly ElevenDbContext _dbContext;

    public IdentityService(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        ITokenService tokenService,
        ElevenDbContext dbContext)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _tokenService = tokenService;
        _dbContext = dbContext;
    }

    public async Task<Result<AuthResponseDto>> RegisterAsync(
        string email,
        string password,
        string firstName,
        string lastName,
        string? guardianName,
        string? guardianPhone,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var existingUser = await _userManager.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            return Result<AuthResponseDto>.Failure(
                Error.Conflict("Auth.EmailAlreadyExists", "A user with this email address already exists."));
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FirstName = firstName.Trim(),
            LastName = lastName.Trim(),
            GuardianName = guardianName?.Trim(),
            GuardianPhone = guardianPhone?.Trim(),
            IsActive = true
        };

        var createResult = await _userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
            return Result<AuthResponseDto>.Failure(Error.Validation("Auth.RegistrationFailed", errors));
        }

        // Ensure default Student role exists
        if (!await _roleManager.RoleExistsAsync(Roles.Student))
        {
            await _roleManager.CreateAsync(new ApplicationRole
            {
                Id = Guid.NewGuid(),
                Name = Roles.Student,
                Description = "Student role with access to enrolled courses and personal assignments",
                IsSystem = true
            });
        }

        await _userManager.AddToRoleAsync(user, Roles.Student);

        var roles = new[] { Roles.Student };
        var permissions = await GetPermissionsForRolesAsync(roles, cancellationToken);

        var tokenResult = await _tokenService.GenerateTokensAsync(
            user.Id,
            user.Email,
            roles,
            permissions,
            ipAddress,
            cancellationToken: cancellationToken);

        var userDto = new UserDto(
            user.Id,
            user.Email,
            user.FirstName,
            user.LastName,
            user.GuardianName,
            user.GuardianPhone,
            user.PreferredLanguage,
            user.TimeZone,
            roles,
            permissions);

        return Result<AuthResponseDto>.Success(new AuthResponseDto(
            tokenResult.AccessToken,
            tokenResult.RefreshToken,
            tokenResult.ExpiresAt,
            userDto));
    }

    public async Task<Result<AuthResponseDto>> LoginAsync(
        string email,
        string password,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return Result<AuthResponseDto>.Failure(
                Error.Unauthorized("Auth.InvalidCredentials", "Invalid email or password."));
        }

        if (!user.IsActive || user.IsDeleted)
        {
            return Result<AuthResponseDto>.Failure(
                Error.Unauthorized("Auth.AccountInactive", "Your account is deactivated. Please contact support."));
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            return Result<AuthResponseDto>.Failure(
                Error.Unauthorized("Auth.AccountLocked", "Your account is temporarily locked due to multiple failed login attempts. Please try again later."));
        }

        var isPasswordValid = await _userManager.CheckPasswordAsync(user, password);
        if (!isPasswordValid)
        {
            await _userManager.AccessFailedAsync(user);
            return Result<AuthResponseDto>.Failure(
                Error.Unauthorized("Auth.InvalidCredentials", "Invalid email or password."));
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        var roles = await _userManager.GetRolesAsync(user);
        var permissions = await GetPermissionsForRolesAsync(roles, cancellationToken);

        var tokenResult = await _tokenService.GenerateTokensAsync(
            user.Id,
            user.Email!,
            roles,
            permissions,
            ipAddress,
            cancellationToken: cancellationToken);

        var userDto = new UserDto(
            user.Id,
            user.Email!,
            user.FirstName,
            user.LastName,
            user.GuardianName,
            user.GuardianPhone,
            user.PreferredLanguage,
            user.TimeZone,
            roles.ToList(),
            permissions);

        return Result<AuthResponseDto>.Success(new AuthResponseDto(
            tokenResult.AccessToken,
            tokenResult.RefreshToken,
            tokenResult.ExpiresAt,
            userDto));
    }

    public async Task<Result<AuthResponseDto>> RefreshTokenAsync(
        string rawRefreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var refreshResult = await _tokenService.RefreshTokensAsync(rawRefreshToken, ipAddress, cancellationToken);
        if (!refreshResult.IsSuccess)
        {
            return Result<AuthResponseDto>.Failure(refreshResult.Error);
        }

        var (userId, tokenResult) = refreshResult.Value;
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Result<AuthResponseDto>.Failure(
                Error.NotFound("Auth.UserNotFound", "The user associated with this token was not found."));
        }

        var roles = await _userManager.GetRolesAsync(user);
        var permissions = await GetPermissionsForRolesAsync(roles, cancellationToken);

        var userDto = new UserDto(
            user.Id,
            user.Email!,
            user.FirstName,
            user.LastName,
            user.GuardianName,
            user.GuardianPhone,
            user.PreferredLanguage,
            user.TimeZone,
            roles.ToList(),
            permissions);

        return Result<AuthResponseDto>.Success(new AuthResponseDto(
            tokenResult.AccessToken,
            tokenResult.RefreshToken,
            tokenResult.ExpiresAt,
            userDto));
    }

    public Task<Result> LogoutAsync(
        string rawRefreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        return _tokenService.RevokeRefreshTokenAsync(rawRefreshToken, ipAddress, cancellationToken);
    }

    private async Task<List<string>> GetPermissionsForRolesAsync(
        IEnumerable<string> roles,
        CancellationToken cancellationToken)
    {
        return await _dbContext.Roles
            .Where(r => roles.Contains(r.Name!))
            .Join(_dbContext.RolePermissions, r => r.Id, rp => rp.RoleId, (r, rp) => rp.PermissionId)
            .Join(_dbContext.Permissions, pid => pid, p => p.Id, (pid, p) => p.Code)
            .Distinct()
            .ToListAsync(cancellationToken);
    }
}
