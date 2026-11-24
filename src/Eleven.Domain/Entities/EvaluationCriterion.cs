using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public sealed class EvaluationCriterion : IHasDisplayOrder, ISoftDeletable, IAuditable
{
    public Guid Id { get; set; }
    public Guid RubricId { get; set; }
    public decimal MaxScore { get; set; }
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }

    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public EvaluationRubric Rubric { get; set; } = null!;
    public ICollection<EvaluationCriterionTranslation> Translations { get; set; } = new List<EvaluationCriterionTranslation>();
}
