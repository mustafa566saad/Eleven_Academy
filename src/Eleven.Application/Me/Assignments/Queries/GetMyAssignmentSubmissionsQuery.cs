using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Me.Assignments.Queries;

public sealed record GetMyAssignmentSubmissionsQuery(Guid AssignmentId)
    : IQuery<IReadOnlyList<StudentSubmissionDetailDto>>;

public class GetMyAssignmentSubmissionsQueryValidator : AbstractValidator<GetMyAssignmentSubmissionsQuery>
{
    public GetMyAssignmentSubmissionsQueryValidator()
    {
        RuleFor(x => x.AssignmentId)
            .NotEmpty().WithMessage("Assignment ID is required.");
    }
}

public class GetMyAssignmentSubmissionsQueryHandler(IStudentAssignmentQueryService queryService)
    : IQueryHandler<GetMyAssignmentSubmissionsQuery, IReadOnlyList<StudentSubmissionDetailDto>>
{
    public Task<Result<IReadOnlyList<StudentSubmissionDetailDto>>> HandleAsync(
        GetMyAssignmentSubmissionsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetAssignmentSubmissionsAsync(query.AssignmentId, cancellationToken);
    }
}
