using Eleven.Domain.Common;
using Eleven.Domain.Enums;

namespace Eleven.Domain.Entities;

public class Submission : ISoftDeletable, IAuditable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AssignmentId { get; set; }
    public Assignment? Assignment { get; set; }
    public Guid StudentId { get; set; }
    public int AttemptNumber { get; set; } = 1;
    public SubmissionStatus Status { get; set; } = SubmissionStatus.Submitted;
    public string? ResponseText { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public bool IsLate { get; set; }
    public decimal? Score { get; set; }
    public decimal? PenaltyPercent { get; set; }
    public decimal? FinalScore { get; set; }
    public string? Feedback { get; set; }
    public DateTimeOffset? GradedAt { get; set; }
    public string? GradedBy { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public ICollection<SubmissionAttachment> Attachments { get; set; } = new List<SubmissionAttachment>();
}
