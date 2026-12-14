using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public record GoogleUserPayload(
    string Subject,
    string Email,
    bool EmailVerified,
    string FirstName,
    string LastName);

public interface IGoogleAuthValidator
{
    Task<Result<GoogleUserPayload>> ValidateIdTokenAsync(
        string idToken,
        CancellationToken cancellationToken = default);
}
