using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Submissions.DTOs;
using Eleven.Domain.Assignments;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Submissions.Grade;

public sealed record GradeSubmissionCommand(
    Guid SubmissionId,
    decimal Score,
    string? Feedback) : ICommand<InstructorSubmissionDetailDto>;

public class GradeSubmissionCommandValidator : AbstractValidator<GradeSubmissionCommand>
{
    public GradeSubmissionCommandValidator()
    {
        RuleFor(x => x.SubmissionId)
            .NotEmpty().WithMessage("Submission ID is required.");

        RuleFor(x => x.Score)
            .GreaterThanOrEqualTo(0m).WithMessage("Score must be greater than or equal to 0.")
            .Must(s => decimal.Round(s, 2) == s).WithMessage("Score cannot have more than 2 decimal places.");

        RuleFor(x => x.Feedback)
            .Custom((feedback, context) =>
            {
                var result = GradingRules.ValidateFeedback(feedback);
                if (!result.IsSuccess)
                {
                    context.AddFailure(nameof(GradeSubmissionCommand.Feedback), result.Error.Description);
                }
            });
    }
}

public class GradeSubmissionCommandHandler(IGradingService gradingService)
    : ICommandHandler<GradeSubmissionCommand, InstructorSubmissionDetailDto>
{
    public Task<Result<InstructorSubmissionDetailDto>> HandleAsync(
        GradeSubmissionCommand command,
        CancellationToken cancellationToken = default)
    {
        return gradingService.GradeAsync(
            command.SubmissionId,
            command.Score,
            command.Feedback,
            cancellationToken);
    }
}
