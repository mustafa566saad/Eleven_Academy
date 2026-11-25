using Eleven.Application.Reports.DTOs;
using FluentValidation;

namespace Eleven.Application.Reports.Validators;

public sealed class EnrollmentsReportQueryValidator : AbstractValidator<EnrollmentsReportQuery>
{
    public EnrollmentsReportQueryValidator()
    {
        RuleFor(x => x.From)
            .LessThanOrEqualTo(x => x.To!.Value)
            .When(x => x.From.HasValue && x.To.HasValue)
            .WithMessage("'from' must be less than or equal to 'to'.");
    }
}
