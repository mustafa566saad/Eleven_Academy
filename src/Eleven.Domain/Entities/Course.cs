using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public class Course : ISoftDeletable, IAuditable, IHasDisplayOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Slug { get; set; } = string.Empty;
    public string? ThumbnailKey { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsPublished { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<CourseTranslation> Translations { get; set; } = new List<CourseTranslation>();
    public ICollection<CourseInstructor> Instructors { get; set; } = new List<CourseInstructor>();
    public ICollection<Cohort> Cohorts { get; set; } = new List<Cohort>();
}

