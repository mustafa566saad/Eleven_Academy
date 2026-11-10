using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Domain.Entities;

public class Session : ISoftDeletable, IAuditable, IHasDisplayOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CohortId { get; set; }
    public Cohort? Cohort { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public SessionType Type { get; set; } = SessionType.Live;
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string? MeetingLink { get; set; }
    public string? Room { get; set; }
    public int DisplayOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<Recording> Recordings { get; set; } = new List<Recording>();
}

