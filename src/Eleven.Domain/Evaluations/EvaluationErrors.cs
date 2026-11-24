namespace Eleven.Domain.Evaluations;

public static class EvaluationErrors
{
    public const string RubricNotFound = "Rubric.NotFound";
    public const string RubricInactive = "Rubric.Inactive";
    public const string RubricCourseMismatch = "Rubric.CourseMismatch";
    public const string RubricHasEvaluations = "Rubric.HasEvaluations";
    public const string RubricNoActiveCriteria = "Rubric.NoActiveCriteria";

    public const string CourseHasRubrics = "Course.HasRubrics";

    public const string CriterionNotFound = "Criterion.NotFound";
    public const string CriterionHasScores = "Criterion.HasScores";
    public const string CriterionMaxScoreLocked = "Criterion.MaxScoreLocked";

    public const string EvaluationNotFound = "Evaluation.NotFound";
    public const string EvaluationStudentNotEligible = "Evaluation.StudentNotEligible";
    public const string EvaluationConcurrencyConflict = "Evaluation.ConcurrencyConflict";
    public const string EvaluationInvalidDate = "Evaluation.InvalidDate";
}
