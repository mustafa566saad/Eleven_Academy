using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Assignments.Queries;

public sealed record GetAssignmentByIdQuery(Guid Id) : IQuery<AssignmentDetailDto>;

public class GetAssignmentByIdQueryValidator : AbstractValidator<GetAssignmentByIdQuery>
{
    public GetAssignmentByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Assignment ID is required.");
    }
}

public class GetAssignmentByIdQueryHandler(IAssignmentService assignmentService)
    : IQueryHandler<GetAssignmentByIdQuery, AssignmentDetailDto>
{
    public Task<Result<AssignmentDetailDto>> HandleAsync(
        GetAssignmentByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        return assignmentService.GetByIdAsync(query.Id, cancellationToken);
    }
}
