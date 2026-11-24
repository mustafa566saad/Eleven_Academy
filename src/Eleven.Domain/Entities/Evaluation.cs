using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public sealed class Evaluation : ISoftDeletable, IAuditable
{
    public Guid Id { get; set; }
    public Guid CohortId { get; set; }
    public Guid StudentId { get; set; }
    public Guid RubricId { get; set; }
    public string EvaluatorUserId { get; set; } = string.Empty;
    public DateOnly EvaluationDate { get; set; }
    public string? Comments { get; set; }
    public bool IsVisible { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public Cohort Cohort { get; set; } = null!;
    public EvaluationRubric Rubric { get; set; } = null!;
    public ICollection<EvaluationScore> Scores { get; set; } = new List<EvaluationScore>();
}
