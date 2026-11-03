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
        string? guardianName,
        string? guardianPhone,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<Result<AuthResponseDto>> LoginAsync(
        string email,
        string password,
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
}
