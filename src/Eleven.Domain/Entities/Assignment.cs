using Eleven.Domain.Assignments;
using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public class Assignment : ISoftDeletable, IAuditable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CohortId { get; set; }
    public Cohort? Cohort { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset DueDate { get; set; }
    public decimal MaxScore { get; set; } = 100m;
    public LatePolicy LatePolicy { get; set; } = LatePolicy.Accept;
    public decimal PenaltyPercentPerDay { get; set; }
    public decimal MaxPenaltyPercent { get; set; }
    public int? MaxAttempts { get; set; }

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public ICollection<AssignmentAttachment> Attachments { get; set; } = new List<AssignmentAttachment>();
    public ICollection<Submission> Submissions { get; set; } = new List<Submission>();
}
