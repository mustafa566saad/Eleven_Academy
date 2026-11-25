using Eleven.Application.Auditing.DTOs;
using FluentValidation;

namespace Eleven.Application.Auditing.Validators;

public sealed class AuditLogQueryValidator : AbstractValidator<AuditLogQuery>
{
    public AuditLogQueryValidator()
    {
        RuleFor(x => x.From)
            .LessThanOrEqualTo(x => x.To!.Value)
            .When(x => x.From.HasValue && x.To.HasValue)
            .WithMessage("'from' must be less than or equal to 'to'.");

        RuleFor(x => x.Action)
            .IsInEnum()
            .When(x => x.Action.HasValue)
            .WithMessage("Invalid audit action.");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("page must be at least 1.");

        RuleFor(x => x.PageSize)
            .GreaterThanOrEqualTo(1)
            .WithMessage("pageSize must be at least 1.");
    }
}
