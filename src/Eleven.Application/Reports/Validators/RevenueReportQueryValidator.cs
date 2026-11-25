using Eleven.Application.Reports.DTOs;
using FluentValidation;

namespace Eleven.Application.Reports.Validators;

public sealed class RevenueReportQueryValidator : AbstractValidator<RevenueReportQuery>
{
    public RevenueReportQueryValidator()
    {
        RuleFor(x => x.From)
            .LessThanOrEqualTo(x => x.To!.Value)
            .When(x => x.From.HasValue && x.To.HasValue)
            .WithMessage("'from' must be less than or equal to 'to'.");

        RuleFor(x => x.GroupBy)
            .Must(g => string.IsNullOrWhiteSpace(g)
                       || string.Equals(g.Trim(), "month", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(g.Trim(), "week", StringComparison.OrdinalIgnoreCase))
            .WithMessage("groupBy must be 'month' or 'week'.");
    }
}
