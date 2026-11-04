using System.Text;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Infrastructure.Identity;

public class IdentityService : IIdentityService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly ITokenService _tokenService;
    private readonly IEmailService _emailService;
    private readonly ElevenDbContext _dbContext;

    public IdentityService(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        ITokenService tokenService,
        IEmailService emailService,
        ElevenDbContext dbContext)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _tokenService = tokenService;
        _emailService = emailService;
        _dbContext = dbContext;
    }

    public async Task<Result<AuthResponseDto>> RegisterAsync(
        string email,
        string password,
        string firstName,
        string lastName,
        string? phone,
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
            Phone = phone?.Trim(),
            PhoneNumber = phone?.Trim(),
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

        // Generate email confirmation token and send email
        var confirmationToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(confirmationToken));
        await SendEmailConfirmationAsync(user.Email!, user.Id, encodedToken, cancellationToken);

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
            user.Phone,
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
            user.Phone,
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
            user.Phone,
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

    public async Task<Result<string>> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Result<string>.Failure(
                Error.NotFound("Auth.UserNotFound", "User not found."));
        }

        if (user.EmailConfirmed)
        {
            return Result<string>.Success("Email is already confirmed.");
        }

        string rawToken = token;
        try
        {
            var decodedBytes = WebEncoders.Base64UrlDecode(token);
            rawToken = Encoding.UTF8.GetString(decodedBytes);
        }
        catch
        {
            rawToken = token;
        }

        var result = await _userManager.ConfirmEmailAsync(user, rawToken);
        if (!result.Succeeded)
        {
            return Result<string>.Failure(
                Error.Validation("Auth.InvalidConfirmationToken", "The confirmation token is invalid or has expired."));
        }

        return Result<string>.Success("Email confirmed successfully.");
    }

    public async Task<Result<string>> ResendConfirmationEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            // Avoid user enumeration
            return Result<string>.Success("If an account exists with this email, a confirmation link has been sent.");
        }

        if (user.EmailConfirmed)
        {
            return Result<string>.Success("Email is already confirmed.");
        }

        var confirmationToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(confirmationToken));
        await SendEmailConfirmationAsync(user.Email!, user.Id, encodedToken, cancellationToken);

        return Result<string>.Success("If an account exists with this email, a confirmation link has been sent.");
    }

    public async Task<Result<string>> ForgotPasswordAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user is null || !user.IsActive || user.IsDeleted)
        {
            // Anti-enumeration: Return generic success message
            return Result<string>.Success("If an account exists with this email, a password reset link has been sent.");
        }

        var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(resetToken));

        var subject = "Reset your Eleven Academy password";
        var body = $"You can reset your password using token: {encodedToken} or by visiting the password reset page.";
        await _emailService.SendEmailAsync(user.Email!, subject, body, isHtml: true, cancellationToken);

        return Result<string>.Success("If an account exists with this email, a password reset link has been sent.");
    }

    public async Task<Result<string>> ResetPasswordAsync(
        string email,
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user is null || !user.IsActive || user.IsDeleted)
        {
            return Result<string>.Failure(
                Error.NotFound("Auth.UserNotFound", "User not found or account is inactive."));
        }

        string rawToken = token;
        try
        {
            var decodedBytes = WebEncoders.Base64UrlDecode(token);
            rawToken = Encoding.UTF8.GetString(decodedBytes);
        }
        catch
        {
            rawToken = token;
        }

        var result = await _userManager.ResetPasswordAsync(user, rawToken, newPassword);
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            return Result<string>.Failure(Error.Validation("Auth.ResetPasswordFailed", errors));
        }

        // Unlock account if it was locked
        if (await _userManager.IsLockedOutAsync(user))
        {
            await _userManager.SetLockoutEndDateAsync(user, null);
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        // Security best practice: Revoke all existing refresh tokens so active sessions are terminated
        var activeTokens = await _dbContext.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        foreach (var t in activeTokens)
        {
            t.RevokedAt = now;
            t.RevokedByIp = "password-reset";
        }
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<string>.Success("Password has been reset successfully. You can now log in with your new password.");
    }

    private async Task SendEmailConfirmationAsync(
        string email,
        Guid userId,
        string encodedToken,
        CancellationToken cancellationToken)
    {
        var subject = "Confirm your Eleven Academy account";
        var body = $"Please confirm your account by navigating to: /api/v1/auth/confirm-email?userId={userId}&token={encodedToken}";
        await _emailService.SendEmailAsync(email, subject, body, isHtml: true, cancellationToken);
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
