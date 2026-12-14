using Eleven.Application.Identity.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IIdentityService
{
    Task<Result<AuthResponseDto>> RegisterAsync(
        string email,
        string password,
        string firstName,
        string lastName,
        string? phone,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<AuthResponseDto>> LoginAsync(
        string email,
        string password,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<AuthResponseDto>> GoogleLoginAsync(
        string idToken,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<AuthResponseDto>> RefreshTokenAsync(
        string rawRefreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result> LogoutAsync(
        string rawRefreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<string>> ConfirmEmailAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken = default);

    Task<Result<string>> ResendConfirmationEmailAsync(
        string email,
        CancellationToken cancellationToken = default);

    Task<Result<string>> ForgotPasswordAsync(
        string email,
        CancellationToken cancellationToken = default);

    Task<Result<string>> ResetPasswordAsync(
        string email,
        string token,
        string newPassword,
        CancellationToken cancellationToken = default);
}
