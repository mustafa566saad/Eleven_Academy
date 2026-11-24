namespace Eleven.Domain.Entities;

public sealed class EvaluationScore
{
    public Guid Id { get; set; }
    public Guid EvaluationId { get; set; }
    public Guid CriterionId { get; set; }
    public decimal Score { get; set; }
    public string? Comment { get; set; }

    public Evaluation Evaluation { get; set; } = null!;
    public EvaluationCriterion Criterion { get; set; } = null!;
}
