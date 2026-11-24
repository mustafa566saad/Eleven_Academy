using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Notifications;
using FluentValidation;

namespace Eleven.Application.Notifications.Validators;

internal static class AnnouncementValidationRules
{
    public static IRuleBuilderOptions<T, string?> ValidAnnouncementTitle<T>(
        this IRuleBuilder<T, string?> ruleBuilder)
    {
        return ruleBuilder
            .NotEmpty().WithMessage("Announcement title is required.")
            .Must(t => t is null || t.Trim().Length <= AnnouncementRules.MaxTitleLength)
            .WithMessage($"Announcement title cannot exceed {AnnouncementRules.MaxTitleLength} characters.");
    }

    public static IRuleBuilderOptions<T, string?> ValidAnnouncementBody<T>(
        this IRuleBuilder<T, string?> ruleBuilder)
    {
        return ruleBuilder
            .NotEmpty().WithMessage("Announcement body is required.")
            .MaximumLength(AnnouncementRules.MaxBodyLength)
            .WithMessage($"Announcement body cannot exceed {AnnouncementRules.MaxBodyLength} characters.");
    }
}

public sealed class CreateAnnouncementRequestValidator : AbstractValidator<CreateAnnouncementRequest>
{
    public CreateAnnouncementRequestValidator()
    {
        RuleFor(x => x.Title).ValidAnnouncementTitle();
        RuleFor(x => x.Body).ValidAnnouncementBody();
        RuleFor(x => x.AudienceType)
            .IsInEnum().WithMessage("Invalid audience type.");

        RuleFor(x => x)
            .Custom((req, context) =>
            {
                var result = AnnouncementRules.ValidateAudience(
                    req.AudienceType,
                    req.AudienceCohortId,
                    req.AudienceRoleName);

                if (!result.IsSuccess)
                {
                    context.AddFailure("Audience", result.Error.Description);
                }
            });
    }
}
