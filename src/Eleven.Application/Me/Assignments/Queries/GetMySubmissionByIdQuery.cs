using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Me.Assignments.Queries;

public sealed record GetMySubmissionByIdQuery(Guid SubmissionId) : IQuery<StudentSubmissionDetailDto>;

public class GetMySubmissionByIdQueryValidator : AbstractValidator<GetMySubmissionByIdQuery>
{
    public GetMySubmissionByIdQueryValidator()
    {
        RuleFor(x => x.SubmissionId)
            .NotEmpty().WithMessage("Submission ID is required.");
    }
}

public class GetMySubmissionByIdQueryHandler(IStudentAssignmentQueryService queryService)
    : IQueryHandler<GetMySubmissionByIdQuery, StudentSubmissionDetailDto>
{
    public Task<Result<StudentSubmissionDetailDto>> HandleAsync(
        GetMySubmissionByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetSubmissionByIdAsync(query.SubmissionId, cancellationToken);
    }
}
