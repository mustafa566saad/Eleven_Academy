using Eleven.Application.Reports.DTOs;
using FluentValidation;

namespace Eleven.Application.Reports.Validators;

public sealed class OverdueReportQueryValidator : AbstractValidator<OverdueReportQuery>
{
    public OverdueReportQueryValidator()
    {
        RuleFor(x => x.MinDaysOverdue)
            .GreaterThanOrEqualTo(0)
            .When(x => x.MinDaysOverdue.HasValue)
            .WithMessage("minDaysOverdue must be greater than or equal to 0.");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("page must be at least 1.");

        RuleFor(x => x.PageSize)
            .GreaterThanOrEqualTo(1)
            .WithMessage("pageSize must be at least 1.");
    }
}
