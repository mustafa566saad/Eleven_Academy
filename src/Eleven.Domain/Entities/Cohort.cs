using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Domain.Entities;

public class Cohort : ISoftDeletable, IAuditable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CourseId { get; set; }
    public Course? Course { get; set; }
    public string Code { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public int? Capacity { get; set; }
    public int EnrolledCount { get; private set; }
    public CohortStatus Status { get; set; } = CohortStatus.Draft;
    public bool IsTrial { get; set; }
    public string? Location { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<Session> Sessions { get; set; } = new List<Session>();
}
