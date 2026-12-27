using System.Text;
using System.Text.Encodings.Web;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Eleven.Infrastructure.Identity;

public class IdentityService : IIdentityService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly ITokenService _tokenService;
    private readonly IEmailService _emailService;
    private readonly ElevenDbContext _dbContext;
    private readonly IConfiguration _configuration;
    private readonly IGoogleAuthValidator _googleAuthValidator;

    public IdentityService(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        ITokenService tokenService,
        IEmailService emailService,
        ElevenDbContext dbContext,
        IConfiguration configuration,
        IGoogleAuthValidator googleAuthValidator)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _tokenService = tokenService;
        _emailService = emailService;
        _dbContext = dbContext;
        _configuration = configuration;
        _googleAuthValidator = googleAuthValidator;
    }

    private static readonly Error MailUnavailable = Error.Failure("Auth.MailUnavailable", "Email delivery is unavailable.");
    private static readonly Error DuplicateEmail = Error.Conflict("Auth.EmailAlreadyExists", "Email already registered.");
    private static readonly Error UnconfirmedEmail = Error.Forbidden("Auth.EmailNotConfirmed", "Confirm your email before signing in.");

    public async Task<Result<RegistrationDto>> RegisterAsync(
        string email,
        string password,
        string firstName,
        string lastName,
        string address,
        string? phone,
        CancellationToken cancellationToken = default)
    {
        email = email.Trim();
        var normalized = _userManager.NormalizeEmail(email);
        if (await _dbContext.Users.IgnoreQueryFilters().AnyAsync(u => u.NormalizedEmail == normalized, cancellationToken))
            return Result<RegistrationDto>.Failure(DuplicateEmail);

        if (!_emailService.CanSend)
            return Result<RegistrationDto>.Failure(MailUnavailable);

        if (!await _roleManager.RoleExistsAsync(Roles.Student))
        {
            return Result<RegistrationDto>.Failure(
                Error.Failure("Roles.StudentMissing", "Default Student role is not configured. Database must be seeded."));
        }

        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = _dbContext.Database.IsRelational()
                ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;

            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                EmailConfirmed = false,
                FirstName = firstName.Trim(),
                LastName = lastName.Trim(),
                Address = address.Trim(),
                Phone = phone?.Trim(),
                PhoneNumber = phone?.Trim(),
                IsActive = true
            };

            IdentityResult createResult;
            try
            {
                createResult = await _userManager.CreateAsync(user, password);
            }
            catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException
                { Number: 2601 or 2627 } sql &&
                (sql.Message.Contains("EmailIndex") || sql.Message.Contains("UserNameIndex")))
            {
                // A concurrent registration won the unique index after the lookup.
                return Result<RegistrationDto>.Failure(DuplicateEmail);
            }

            if (createResult.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
                return Result<RegistrationDto>.Failure(DuplicateEmail);

            if (!createResult.Succeeded)
            {
                var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
                return Result<RegistrationDto>.Failure(Error.Validation("Auth.RegistrationFailed", errors));
            }

            var addRoleResult = await _userManager.AddToRoleAsync(user, Roles.Student);
            if (!addRoleResult.Succeeded)
            {
                var errors = string.Join("; ", addRoleResult.Errors.Select(e => e.Description));
                return Result<RegistrationDto>.Failure(Error.Validation("Auth.RoleAssignmentFailed", errors));
            }

            // Generate email confirmation token and send email
            var confirmationToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(confirmationToken));
            await SendEmailConfirmationAsync(user.Email!, user.Id, encodedToken, cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result<RegistrationDto>.Success(new RegistrationDto(RequiresEmailConfirmation: true));
        });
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

        if (!user.EmailConfirmed)
            return Result<AuthResponseDto>.Failure(UnconfirmedEmail);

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

    public async Task<Result<AuthResponseDto>> GoogleLoginAsync(
        string idToken,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var validationResult = await _googleAuthValidator.ValidateIdTokenAsync(idToken, cancellationToken);
        if (!validationResult.IsSuccess)
        {
            return Result<AuthResponseDto>.Failure(validationResult.Error);
        }

        var payload = validationResult.Value;
        const string providerName = "Google";

        var user = await _userManager.FindByLoginAsync(providerName, payload.Subject);
        var isLinked = user is not null;

        if (user is null)
        {
            user = await _userManager.FindByEmailAsync(payload.Email);
        }

        if (user is not null)
        {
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

            // Never activate a pending password by linking a different sign-in method.
            if (!user.EmailConfirmed)
                return Result<AuthResponseDto>.Failure(UnconfirmedEmail);

            if (!isLinked)
            {
                var addLoginResult = await _userManager.AddLoginAsync(
                    user,
                    new UserLoginInfo(providerName, payload.Subject, providerName));
                if (!addLoginResult.Succeeded)
                {
                    var errors = string.Join("; ", addLoginResult.Errors.Select(e => e.Description));
                    return Result<AuthResponseDto>.Failure(Error.Failure("Auth.GoogleLinkFailed", errors));
                }
            }

            var existingRoles = await _userManager.GetRolesAsync(user);
            var existingPermissions = await GetPermissionsForRolesAsync(existingRoles, cancellationToken);

            var existingTokenResult = await _tokenService.GenerateTokensAsync(
                user.Id,
                user.Email!,
                existingRoles,
                existingPermissions,
                ipAddress,
                cancellationToken: cancellationToken);

            var existingUserDto = new UserDto(
                user.Id,
                user.Email!,
                user.FirstName,
                user.LastName,
                user.Phone,
                user.PreferredLanguage,
                user.TimeZone,
                existingRoles.ToList(),
                existingPermissions);

            return Result<AuthResponseDto>.Success(new AuthResponseDto(
                existingTokenResult.AccessToken,
                existingTokenResult.RefreshToken,
                existingTokenResult.ExpiresAt,
                existingUserDto));
        }

        if (!await _roleManager.RoleExistsAsync(Roles.Student))
        {
            return Result<AuthResponseDto>.Failure(
                Error.Failure("Roles.StudentMissing", "Default Student role is not configured. Database must be seeded."));
        }

        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = _dbContext.Database.IsRelational()
                ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;

            var newUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = payload.Email,
                Email = payload.Email,
                EmailConfirmed = payload.EmailVerified,
                FirstName = payload.FirstName,
                LastName = payload.LastName,
                IsActive = true
            };

            var createResult = await _userManager.CreateAsync(newUser);
            if (!createResult.Succeeded)
            {
                var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
                return Result<AuthResponseDto>.Failure(Error.Validation("Auth.RegistrationFailed", errors));
            }

            var addLoginResult = await _userManager.AddLoginAsync(
                newUser,
                new UserLoginInfo(providerName, payload.Subject, providerName));
            if (!addLoginResult.Succeeded)
            {
                var errors = string.Join("; ", addLoginResult.Errors.Select(e => e.Description));
                return Result<AuthResponseDto>.Failure(Error.Failure("Auth.GoogleLinkFailed", errors));
            }

            var addRoleResult = await _userManager.AddToRoleAsync(newUser, Roles.Student);
            if (!addRoleResult.Succeeded)
            {
                var errors = string.Join("; ", addRoleResult.Errors.Select(e => e.Description));
                return Result<AuthResponseDto>.Failure(Error.Validation("Auth.RoleAssignmentFailed", errors));
            }

            var roles = new[] { Roles.Student };
            var permissions = await GetPermissionsForRolesAsync(roles, cancellationToken);

            var tokenResult = await _tokenService.GenerateTokensAsync(
                newUser.Id,
                newUser.Email!,
                roles,
                permissions,
                ipAddress,
                cancellationToken: cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            var userDto = new UserDto(
                newUser.Id,
                newUser.Email!,
                newUser.FirstName,
                newUser.LastName,
                newUser.Phone,
                newUser.PreferredLanguage,
                newUser.TimeZone,
                roles,
                permissions);

            return Result<AuthResponseDto>.Success(new AuthResponseDto(
                tokenResult.AccessToken,
                tokenResult.RefreshToken,
                tokenResult.ExpiresAt,
                userDto));
        });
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
        if (!_emailService.CanSend)
            return Result<string>.Failure(MailUnavailable);

        const string genericResponse = "If an account exists with this email, a confirmation link has been sent.";

        var user = await _userManager.FindByEmailAsync(email);
        if (user is null || !user.IsActive || user.IsDeleted || user.EmailConfirmed)
        {
            // Anti-enumeration: Return identical generic response across all cases
            return Result<string>.Success(genericResponse);
        }

        var confirmationToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(confirmationToken));
        await SendEmailConfirmationAsync(user.Email!, user.Id, encodedToken, cancellationToken);

        return Result<string>.Success(genericResponse);
    }

    public async Task<Result<string>> ForgotPasswordAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        const string genericResponse = "If an account exists with this email, a password reset link has been sent.";

        var user = await _userManager.FindByEmailAsync(email);
        if (user is null || !user.IsActive || user.IsDeleted)
        {
            // Anti-enumeration: Return generic success message
            return Result<string>.Success(genericResponse);
        }

        var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(resetToken));

        var resetBaseUrl = _configuration["Frontend:ResetPasswordUrl"] ?? "http://localhost:4200/reset-password";
        var separator = resetBaseUrl.Contains('?') ? "&" : "?";
        var resetLink = $"{resetBaseUrl}{separator}email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(encodedToken)}";

        var safeEmail = HtmlEncoder.Default.Encode(user.Email!);
        var safeLink = HtmlEncoder.Default.Encode(resetLink);

        var subject = "Reset your Eleven Academy password";
        var body = $"<p>Hello,</p><p>You requested a password reset for <strong>{safeEmail}</strong>.</p><p><a href=\"{safeLink}\">Click here to reset your password</a></p><p>If you did not request this, please ignore this email.</p>";
        await _emailService.SendEmailAsync(user.Email!, subject, body, isHtml: true, cancellationToken);

        return Result<string>.Success(genericResponse);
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
            // Anti-enumeration: Return identical failure for missing vs inactive users
            return Result<string>.Failure(
                Error.NotFound("Auth.InvalidResetRequest", "Invalid password reset request."));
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
        var page = _configuration["Frontend:ConfirmEmailUrl"];
        if (!Uri.TryCreate(page, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)))
        {
            throw new InvalidOperationException("Frontend:ConfirmEmailUrl must be an absolute HTTPS URL.");
        }

        var link = QueryHelpers.AddQueryString(page, "userId", userId.ToString());
        link = QueryHelpers.AddQueryString(link, "token", encodedToken);
        var body = $"<p><a href='{HtmlEncoder.Default.Encode(link)}'>{subject}</a></p>";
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
