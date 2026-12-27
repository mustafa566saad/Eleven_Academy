using System.ComponentModel.DataAnnotations;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace Eleven.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>, ISoftDeletable, IAuditable
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;

    public string? Phone { get; set; }
    public string? Address { get; set; }

    public string? ProfilePictureStorageKey { get; set; }
    public string TimeZone { get; set; } = "Africa/Cairo";
    public string PreferredLanguage { get; set; } = "ar";

    public bool IsActive { get; set; } = true;

    [Timestamp]
    public byte[]? RowVersion { get; set; }

    // Soft delete
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    // Audit fields
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}
