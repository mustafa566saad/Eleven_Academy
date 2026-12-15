using Eleven.Application.Admissions.DTOs;
using Eleven.Domain.Admissions;
using Eleven.Domain.Common;

namespace Eleven.Application.Admissions;

public interface IAdmissions
{
    Task<Result<Quote>> Preview(Selection input, CancellationToken ct);
    Task<Result<RequestDetail>> Submit(Submission input, Guid? reconfirm, CancellationToken ct);
    Task<Result<RequestDetail>> Cancel(Guid id, Cancellation input, CancellationToken ct);
    Task<Result<AdminDetail>> Decide(Guid id, EnrollmentRequestStatus next, Decision input, CancellationToken ct);
    Task<Result<AdminDetail>> Pay(Guid id, AdmissionPayment input, CancellationToken ct);
    Task<Result<AdminDetail>> ReturnCash(Guid id, CashReturn input, CancellationToken ct);
    Task<Result<RequestDetail>> Mine(Guid id, CancellationToken ct);
    Task<Result<AdminDetail>> Detail(Guid id, CancellationToken ct);
    Task<Result<PagedResult<RequestSummary>>> MyList(EnrollmentRequestStatus? status, int page, int pageSize, CancellationToken ct);
    Task<Result<PagedResult<AdminRow>>> List(AdmissionsFilter filter, CancellationToken ct);
    Task<Result<AdmissionsStats>> Statistics(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct);
    Task<Result<TrialSetting>> SetTrial(Guid cohortId, TrialSetting input, CancellationToken ct);
    Task<Result<PagedResult<AvailableCohort>>> Cohorts(Guid courseId, int page, int pageSize, CancellationToken ct);
    Task<Result<PagedResult<PublicPlan>>> Plans(Guid courseId, int page, int pageSize, CancellationToken ct);
    Task<Result<PagedResult<PublicPackage>>> Packages(int page, int pageSize, CancellationToken ct);
    Task Sweep(CancellationToken ct);
}
