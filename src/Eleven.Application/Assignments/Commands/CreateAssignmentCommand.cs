using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Assignments.Commands;

public sealed record CreateAssignmentCommand(
    Guid CohortId,
    string Title,
    string Description,
    DateTimeOffset DueDate,
    decimal MaxScore,
    LatePolicy LatePolicy,
    decimal PenaltyPercentPerDay,
    decimal MaxPenaltyPercent,
    int? MaxAttempts) : ICommand<AssignmentDetailDto>;

public class CreateAssignmentCommandValidator : AbstractValidator<CreateAssignmentCommand>
{
    public CreateAssignmentCommandValidator(IDateTimeProvider dateTimeProvider)
    {
        RuleFor(x => x.CohortId)
            .NotEmpty().WithMessage("Cohort ID is required.");

        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Assignment title is required.")
            .MaximumLength(200).WithMessage("Assignment title cannot exceed 200 characters.");

        RuleFor(x => x.Description)
            .NotEmpty().WithMessage("Assignment description is required.")
            .MaximumLength(4000).WithMessage("Assignment description cannot exceed 4000 characters.");

        RuleFor(x => x.DueDate)
            .Must(due => due > dateTimeProvider.UtcNowOffset)
            .WithMessage("DueDate must be in the future.");

        RuleFor(x => x.LatePolicy)
            .IsInEnum().WithMessage("Invalid late policy.");

        RuleFor(x => x).Custom((cmd, context) =>
        {
            var maxScoreResult = GradingRules.ValidateMaxScore(cmd.MaxScore);
            if (!maxScoreResult.IsSuccess)
            {
                context.AddFailure(nameof(cmd.MaxScore), maxScoreResult.Error.Description);
            }

            if (Enum.IsDefined(cmd.LatePolicy))
            {
                var lateResult = LateSettingsValidator.Validate(
                    new LateSettings(cmd.LatePolicy, cmd.PenaltyPercentPerDay, cmd.MaxPenaltyPercent));

                if (!lateResult.IsSuccess)
                {
                    if (lateResult.Error.Code == "LateSettings.InvalidPenaltyPercentPerDay")
                    {
                        context.AddFailure(nameof(cmd.PenaltyPercentPerDay), lateResult.Error.Description);
                    }
                    else if (lateResult.Error.Code == "LateSettings.InvalidMaxPenaltyPercent")
                    {
                        context.AddFailure(nameof(cmd.MaxPenaltyPercent), lateResult.Error.Description);
                    }
                    else if (lateResult.Error.Code == "LateSettings.PenaltyMustBeZero")
                    {
                        if (cmd.PenaltyPercentPerDay != 0m)
                        {
                            context.AddFailure(nameof(cmd.PenaltyPercentPerDay), lateResult.Error.Description);
                        }
                        if (cmd.MaxPenaltyPercent != 0m)
                        {
                            context.AddFailure(nameof(cmd.MaxPenaltyPercent), lateResult.Error.Description);
                        }
                    }
                }
            }

            var attemptsResult = SubmissionAttemptRules.ValidateMaxAttempts(cmd.MaxAttempts);
            if (!attemptsResult.IsSuccess)
            {
                context.AddFailure(nameof(cmd.MaxAttempts), attemptsResult.Error.Description);
            }
        });
    }
}

public class CreateAssignmentCommandHandler(IAssignmentService assignmentService)
    : ICommandHandler<CreateAssignmentCommand, AssignmentDetailDto>
{
    public Task<Result<AssignmentDetailDto>> HandleAsync(
        CreateAssignmentCommand command,
        CancellationToken cancellationToken = default)
    {
        return assignmentService.CreateAsync(
            command.CohortId,
            command.Title,
            command.Description,
            command.DueDate,
            command.MaxScore,
            command.LatePolicy,
            command.PenaltyPercentPerDay,
            command.MaxPenaltyPercent,
            command.MaxAttempts,
            cancellationToken);
    }
}
