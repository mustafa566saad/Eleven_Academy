using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Google.Apis.Auth;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Identity;

public class GoogleAuthValidator : IGoogleAuthValidator
{
    private readonly GoogleAuthOptions _options;

    public GoogleAuthValidator(IOptions<GoogleAuthOptions> options)
    {
        _options = options.Value;
    }

    public async Task<Result<GoogleUserPayload>> ValidateIdTokenAsync(
        string idToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ClientId))
        {
            return Result<GoogleUserPayload>.Failure(
                Error.Failure("Auth.GoogleNotConfigured", "Google Sign-In is not configured on the server."));
        }

        try
        {
            var settings = new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = [_options.ClientId]
            };

            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken, settings);

            if (string.IsNullOrWhiteSpace(payload.Email) || !payload.EmailVerified)
            {
                return Result<GoogleUserPayload>.Failure(
                    Error.Unauthorized("Auth.GoogleEmailNotVerified", "Google account email is not verified."));
            }

            var firstName = !string.IsNullOrWhiteSpace(payload.GivenName)
                ? payload.GivenName.Trim()
                : payload.Email.Split('@')[0];
            var lastName = !string.IsNullOrWhiteSpace(payload.FamilyName)
                ? payload.FamilyName.Trim()
                : string.Empty;

            return Result<GoogleUserPayload>.Success(new GoogleUserPayload(
                payload.Subject,
                payload.Email.Trim(),
                payload.EmailVerified,
                firstName,
                lastName));
        }
        catch (InvalidJwtException)
        {
            return Result<GoogleUserPayload>.Failure(
                Error.Unauthorized("Auth.InvalidGoogleToken", "Invalid or expired Google ID token."));
        }
    }
}
