using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

/// <summary>
/// Represents an instructor profile within the academy catalog.
/// </summary>
public class Instructor : ISoftDeletable, IAuditable, IHasDisplayOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Optional foreign key to the login user account.
    /// </summary>
    public Guid? UserId { get; set; }

    /// <summary>
    /// Storage key of the instructor's profile photo under public/instructors.
    /// </summary>
    public string? PhotoKey { get; set; }

    /// <summary>
    /// Display sort order (ascending).
    /// </summary>
    public int DisplayOrder { get; set; }

    /// <summary>
    /// Whether the instructor profile is active and publicly visible.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Audit timestamp for record creation in UTC.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// User or system actor that created the record.
    /// </summary>
    public string? CreatedBy { get; set; }

    /// <summary>
    /// Audit timestamp for the last record update in UTC.
    /// </summary>
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>
    /// User or system actor that last updated the record.
    /// </summary>
    public string? UpdatedBy { get; set; }

    /// <summary>
    /// Soft delete flag.
    /// </summary>
    public bool IsDeleted { get; set; }

    /// <summary>
    /// Soft delete timestamp in UTC.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Localized translations for the instructor profile.
    /// </summary>
    public ICollection<InstructorTranslation> Translations { get; set; } = new List<InstructorTranslation>();
}
