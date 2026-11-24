using Eleven.Domain.Common;
using Eleven.Domain.Notifications;

namespace Eleven.Domain.Entities;

public sealed class Announcement : ISoftDeletable, IAuditable
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public AnnouncementAudienceType AudienceType { get; set; }
    public Guid? AudienceCohortId { get; set; }
    public string? AudienceRoleName { get; set; }
    public bool IsPublished { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public Cohort? AudienceCohort { get; set; }
}
