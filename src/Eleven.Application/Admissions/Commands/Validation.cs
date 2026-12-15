using Eleven.Application.Admissions.DTOs;
using FluentValidation;

namespace Eleven.Application.Admissions.Commands;

public class SelectionValidator : AbstractValidator<Selection>
{
    public SelectionValidator()
    {
        RuleFor(x => x.CohortId).NotEmpty();
        RuleFor(x => x.CouponCodes).Must(x => x == null || x.Length <= 30);
        RuleForEach(x => x.CouponCodes).NotEmpty().MaximumLength(50);
        RuleForEach(x => x.AdditionalCohortIds).NotEmpty();
    }
}

public class SubmissionValidator : AbstractValidator<Submission>
{
    public SubmissionValidator()
    {
        RuleFor(x => x.StudentNotes).MaximumLength(2000);
        RuleFor(x => x.QuoteReference).MaximumLength(64);
    }
}

public class DecisionValidator : AbstractValidator<Decision>
{
    public DecisionValidator()
    {
        RuleFor(x => x.ClientRequestId).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Reason).MaximumLength(500);
        RuleFor(x => x.AdminNotes).MaximumLength(2000);
    }
}

public class AdmissionPaymentValidator : AbstractValidator<AdmissionPayment>
{
    public AdmissionPaymentValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0).PrecisionScale(18, 2, true);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}
