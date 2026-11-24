using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public sealed class EvaluationCriterionTranslation : ITranslation
{
    public Guid Id { get; set; }
    public Guid CriterionId { get; set; }
    public string LanguageCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public EvaluationCriterion Criterion { get; set; } = null!;
}
