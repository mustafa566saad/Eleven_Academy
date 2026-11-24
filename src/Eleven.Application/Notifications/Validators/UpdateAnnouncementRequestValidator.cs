using Eleven.Application.Notifications.DTOs;
using Eleven.Domain.Notifications;
using FluentValidation;

namespace Eleven.Application.Notifications.Validators;

public sealed class UpdateAnnouncementRequestValidator : AbstractValidator<UpdateAnnouncementRequest>
{
    public UpdateAnnouncementRequestValidator()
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
