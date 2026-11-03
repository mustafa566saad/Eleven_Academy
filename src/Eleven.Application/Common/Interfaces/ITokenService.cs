using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public record TokenGenerationResult(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt);

public interface ITokenService
{
    Task<TokenGenerationResult> GenerateTokensAsync(
        Guid userId,
        string email,
        IEnumerable<string> roles,
        IEnumerable<string> permissions,
        string? ipAddress = null,
        Guid? existingFamilyId = null,
        CancellationToken cancellationToken = default);

    Task<Result<(Guid UserId, TokenGenerationResult Tokens)>> RefreshTokensAsync(
        string rawRefreshToken,
        string? ipAddress = null,
        CancellationToken cancellationToken = default);

    Task<Result> RevokeRefreshTokenAsync(
        string rawRefreshToken,
        string? ipAddress = null,
        CancellationToken cancellationToken = default);
}

