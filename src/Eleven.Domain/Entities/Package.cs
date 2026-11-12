using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public class Package : ISoftDeletable, IAuditable, IHasDisplayOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Slug { get; set; } = string.Empty;
    public string? ThumbnailStorageKey { get; set; }
    public decimal Price { get; set; }
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<PackageTranslation> Translations { get; set; } = new List<PackageTranslation>();
    public ICollection<PackageCourse> Courses { get; set; } = new List<PackageCourse>();
}

