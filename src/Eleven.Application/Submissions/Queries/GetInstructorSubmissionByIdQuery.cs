using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Submissions.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Submissions.Queries;

public sealed record GetInstructorSubmissionByIdQuery(Guid SubmissionId) : IQuery<InstructorSubmissionDetailDto>;

public class GetInstructorSubmissionByIdQueryValidator : AbstractValidator<GetInstructorSubmissionByIdQuery>
{
    public GetInstructorSubmissionByIdQueryValidator()
    {
        RuleFor(x => x.SubmissionId)
            .NotEmpty().WithMessage("Submission ID is required.");
    }
}

public class GetInstructorSubmissionByIdQueryHandler(IGradingService gradingService)
    : IQueryHandler<GetInstructorSubmissionByIdQuery, InstructorSubmissionDetailDto>
{
    public Task<Result<InstructorSubmissionDetailDto>> HandleAsync(
        GetInstructorSubmissionByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        return gradingService.GetByIdAsync(query.SubmissionId, cancellationToken);
    }
}
