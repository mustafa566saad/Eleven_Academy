using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Enrollments.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Me.Enrollments.Queries;

public record GetMyEnrollmentInstallmentsQuery(Guid EnrollmentId) : IQuery<StudentEnrollmentInstallmentsDto>;

public class GetMyEnrollmentInstallmentsQueryValidator : AbstractValidator<GetMyEnrollmentInstallmentsQuery>
{
    public GetMyEnrollmentInstallmentsQueryValidator()
    {
        RuleFor(x => x.EnrollmentId)
            .NotEmpty().WithMessage("Enrollment ID is required.");
    }
}

public class GetMyEnrollmentInstallmentsQueryHandler(IStudentEnrollmentQueryService queryService)
    : IQueryHandler<GetMyEnrollmentInstallmentsQuery, StudentEnrollmentInstallmentsDto>
{
    public Task<Result<StudentEnrollmentInstallmentsDto>> HandleAsync(
        GetMyEnrollmentInstallmentsQuery query,
        CancellationToken cancellationToken = default)
    {
        return queryService.GetMyEnrollmentInstallmentsAsync(query.EnrollmentId, cancellationToken);
    }
}
