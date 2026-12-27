using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Eleven.Infrastructure.Identity;

public class JwtTokenService : ITokenService
{
    private readonly ElevenDbContext _dbContext;
    private readonly IConfiguration _configuration;
    private readonly IDateTimeProvider _dateTimeProvider;

    public JwtTokenService(
        ElevenDbContext dbContext,
        IConfiguration configuration,
        IDateTimeProvider dateTimeProvider)
    {
        _dbContext = dbContext;
        _configuration = configuration;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<TokenGenerationResult> GenerateTokensAsync(
        Guid userId,
        string email,
        IEnumerable<string> roles,
        IEnumerable<string> permissions,
        string? ipAddress = null,
        Guid? existingFamilyId = null,
        CancellationToken cancellationToken = default)
    {
        var nowOffset = _dateTimeProvider.UtcNowOffset;
        var jwtSection = _configuration.GetSection("Jwt");
        var key = jwtSection["Key"];
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
        {
            throw new InvalidOperationException("Jwt:Key is not configured or is less than 32 bytes.");
        }
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";
        var expiryMinutes = int.TryParse(jwtSection["ExpiryMinutes"], out var exp) ? exp : 15;
        var refreshExpiryDays = int.TryParse(jwtSection["RefreshTokenExpiryDays"], out var rExp) ? rExp : 7;

        var jwtId = Guid.NewGuid().ToString("N");
        var expiresAtOffset = nowOffset.AddMinutes(expiryMinutes);

        var securityStamp = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.SecurityStamp)
            .FirstOrDefaultAsync(cancellationToken);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(JwtRegisteredClaimNames.Jti, jwtId)
        };

        if (!string.IsNullOrEmpty(securityStamp))
        {
            claims.Add(new Claim("sec_stamp", securityStamp));
        }

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        foreach (var perm in permissions)
        {
            claims.Add(new Claim("permission", perm));
        }

        var symmetricKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
        var signingCredentials = new SigningCredentials(symmetricKey, SecurityAlgorithms.HmacSha256);

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expiresAtOffset.UtcDateTime,
            Issuer = issuer,
            Audience = audience,
            SigningCredentials = signingCredentials
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        var securityToken = tokenHandler.CreateToken(tokenDescriptor);
        var accessToken = tokenHandler.WriteToken(securityToken);

        // Generate Refresh Token
        var rawRefreshToken = GenerateSecureRandomString();
        var tokenHash = HashToken(rawRefreshToken);
        var familyId = existingFamilyId ?? Guid.NewGuid();
        var refreshExpiresAt = nowOffset.AddDays(refreshExpiryDays);

        var refreshTokenEntity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash,
            JwtId = jwtId,
            CreatedAt = nowOffset,
            ExpiresAt = refreshExpiresAt,
            FamilyId = familyId,
            CreatedByIp = ipAddress
        };

        _dbContext.RefreshTokens.Add(refreshTokenEntity);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new TokenGenerationResult(accessToken, rawRefreshToken, expiresAtOffset);
    }

    public async Task<Result<(Guid UserId, TokenGenerationResult Tokens)>> RefreshTokensAsync(
        string rawRefreshToken,
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = HashToken(rawRefreshToken);
        var token = await _dbContext.RefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (token is null)
        {
            return Result<(Guid, TokenGenerationResult)>.Failure(
                Error.Unauthorized("Auth.InvalidRefreshToken", "The refresh token is invalid."));
        }

        var nowOffset = _dateTimeProvider.UtcNowOffset;

        // Reuse detection: If token was already revoked, revoke the ENTIRE token family!
        if (token.RevokedAt is not null)
        {
            await RevokeFamilyAsync(token.FamilyId, nowOffset, ipAddress, cancellationToken);
            return Result<(Guid, TokenGenerationResult)>.Failure(
                Error.Unauthorized("Auth.TokenReuseDetected", "Token reuse detected. All sessions in this family were revoked."));
        }

        if (token.ExpiresAt <= nowOffset)
        {
            return Result<(Guid, TokenGenerationResult)>.Failure(
                Error.Unauthorized("Auth.RefreshTokenExpired", "The refresh token has expired."));
        }

        // Token is valid. Rotate it.
        var user = await _dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == token.UserId, cancellationToken);

        if (user is null || !user.IsActive || user.IsDeleted || !user.EmailConfirmed)
        {
            return Result<(Guid, TokenGenerationResult)>.Failure(
                Error.Unauthorized("Auth.UserInactive", "The account is inactive or disabled."));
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

        var newRawRefreshToken = GenerateSecureRandomString();
        var newTokenHash = HashToken(newRawRefreshToken);

        if (_dbContext.Database.IsRelational())
        {
            var rowsAffected = await _dbContext.RefreshTokens
                .Where(t => t.Id == token.Id && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.RevokedAt, nowOffset)
                    .SetProperty(t => t.RevokedByIp, ipAddress)
                    .SetProperty(t => t.ReplacedByTokenHash, newTokenHash),
                    cancellationToken);

            if (rowsAffected == 0)
            {
                await RevokeFamilyAsync(token.FamilyId, nowOffset, ipAddress, cancellationToken);
                return Result<(Guid, TokenGenerationResult)>.Failure(
                    Error.Unauthorized("Auth.TokenReuseDetected", "Token reuse detected. All sessions in this family were revoked."));
            }
        }
        else
        {
            token.RevokedAt = nowOffset;
            token.RevokedByIp = ipAddress;
            token.ReplacedByTokenHash = newTokenHash;
        }

        var jwtSection = _configuration.GetSection("Jwt");
        var key = jwtSection["Key"];
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
        {
            throw new InvalidOperationException("Jwt:Key is not configured or is less than 32 bytes.");
        }
        var issuer = jwtSection["Issuer"] ?? "ElevenAcademy";
        var audience = jwtSection["Audience"] ?? "ElevenAcademyClient";
        var expiryMinutes = int.TryParse(jwtSection["ExpiryMinutes"], out var exp) ? exp : 15;
        var refreshExpiryDays = int.TryParse(jwtSection["RefreshTokenExpiryDays"], out var rExp) ? rExp : 7;

        var jwtId = Guid.NewGuid().ToString("N");
        var expiresAtOffset = nowOffset.AddMinutes(expiryMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(JwtRegisteredClaimNames.Jti, jwtId)
        };

        if (!string.IsNullOrEmpty(user.SecurityStamp))
        {
            claims.Add(new Claim("sec_stamp", user.SecurityStamp));
        }

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        foreach (var perm in permissions)
        {
            claims.Add(new Claim("permission", perm));
        }

        var symmetricKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
        var signingCredentials = new SigningCredentials(symmetricKey, SecurityAlgorithms.HmacSha256);

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expiresAtOffset.UtcDateTime,
            Issuer = issuer,
            Audience = audience,
            SigningCredentials = signingCredentials
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        var securityToken = tokenHandler.CreateToken(tokenDescriptor);
        var accessToken = tokenHandler.WriteToken(securityToken);

        var newRefreshTokenEntity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = newTokenHash,
            JwtId = jwtId,
            CreatedAt = nowOffset,
            ExpiresAt = nowOffset.AddDays(refreshExpiryDays),
            FamilyId = token.FamilyId,
            CreatedByIp = ipAddress
        };

        _dbContext.RefreshTokens.Add(newRefreshTokenEntity);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var tokens = new TokenGenerationResult(accessToken, newRawRefreshToken, expiresAtOffset);
        return Result<(Guid, TokenGenerationResult)>.Success((user.Id, tokens));
    }

    public async Task<Result> RevokeRefreshTokenAsync(
        string rawRefreshToken,
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = HashToken(rawRefreshToken);
        var token = await _dbContext.RefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (token is null)
        {
            return Result.Failure(Error.NotFound("Auth.TokenNotFound", "Refresh token not found."));
        }

        if (token.RevokedAt is not null)
        {
            return Result.Success();
        }

        token.RevokedAt = _dateTimeProvider.UtcNowOffset;
        token.RevokedByIp = ipAddress;

        var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == token.UserId, cancellationToken);
        if (user is not null)
        {
            user.SecurityStamp = Guid.NewGuid().ToString("N");
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private async Task RevokeFamilyAsync(
        Guid familyId,
        DateTimeOffset nowOffset,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var tokens = await _dbContext.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var t in tokens)
        {
            t.RevokedAt = nowOffset;
            t.RevokedByIp = ipAddress;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string GenerateSecureRandomString()
    {
        var bytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(bytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
    }

    private static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
