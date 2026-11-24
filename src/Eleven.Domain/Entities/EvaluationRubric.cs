using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public sealed class EvaluationRubric : ISoftDeletable, IAuditable
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public Course Course { get; set; } = null!;
    public ICollection<EvaluationCriterion> Criteria { get; set; } = new List<EvaluationCriterion>();
}
