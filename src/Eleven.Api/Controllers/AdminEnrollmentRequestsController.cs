using Eleven.Application.Admissions;
using Eleven.Application.Admissions.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Admissions;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/enrollment-requests")]
[ProducesResponseType<ValidationProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(409)]
[ProducesResponseType<ProblemDetails>(404)]
public sealed class AdminEnrollmentRequestsController(IAdmissions service) : BaseApiController
{
    [HttpGet, HasPermission(Permissions.AdmissionsRead)]
    [ProducesResponseType<PagedResult<AdminRow>>(200)]
    public async Task<IActionResult> List([FromQuery] AdmissionsFilter filter, CancellationToken ct) =>
        HandleResult(await service.List(filter, ct));

    [HttpGet("statistics"), HasPermission(Permissions.AdmissionsReports)]
    [ProducesResponseType<AdmissionsStats>(200)]
    public async Task<IActionResult> Statistics(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
        HandleResult(await service.Statistics(from, to, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.AdmissionsRead)]
    [ProducesResponseType<AdminDetail>(200)]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct) =>
        HandleResult(await service.Detail(id, ct));

    [HttpPatch("{id:guid}/approve"), HasPermission(Permissions.AdmissionsApprove)]
    [HasPermission(Permissions.AdmissionsRead)]
    [ProducesResponseType<AdminDetail>(200)]
    public async Task<IActionResult> Approve(Guid id, Decision input, CancellationToken ct) =>
        HandleResult(await service.Decide(id, EnrollmentRequestStatus.Approved, input, ct));

    [HttpPatch("{id:guid}/reject"), HasPermission(Permissions.AdmissionsReject)]
    [HasPermission(Permissions.AdmissionsRead)]
    [ProducesResponseType<AdminDetail>(200)]
    public async Task<IActionResult> Reject(Guid id, Decision input, CancellationToken ct) =>
        HandleResult(await service.Decide(id, EnrollmentRequestStatus.Rejected, input, ct));

    [HttpPatch("{id:guid}/waitlist"), HasPermission(Permissions.AdmissionsWaitlist)]
    [HasPermission(Permissions.AdmissionsRead)]
    [ProducesResponseType<AdminDetail>(200)]
    public async Task<IActionResult> Waitlist(Guid id, Decision input, CancellationToken ct) =>
        HandleResult(await service.Decide(id, EnrollmentRequestStatus.Waitlisted, input, ct));

    [HttpPatch("{id:guid}/cancel"), HasPermission(Permissions.AdmissionsCancel)]
    [HasPermission(Permissions.AdmissionsRead)]
    [ProducesResponseType<AdminDetail>(200)]
    public async Task<IActionResult> Cancel(Guid id, Decision input, CancellationToken ct) =>
        HandleResult(await service.Decide(id, EnrollmentRequestStatus.Cancelled, input, ct));

    [HttpPost("{id:guid}/payments"), HasPermission(Permissions.PaymentsWrite)]
    [HasPermission(Permissions.AdmissionsRead)]
    [ProducesResponseType<AdminDetail>(200)]
    public async Task<IActionResult> Pay(Guid id, AdmissionPayment input, CancellationToken ct) =>
        HandleResult(await service.Pay(id, input, ct));

    [HttpPost("{id:guid}/cash-return"), HasPermission(Permissions.PaymentsRefund)]
    [HasPermission(Permissions.AdmissionsRead)]
    [ProducesResponseType<AdminDetail>(200)]
    public async Task<IActionResult> ReturnCash(Guid id, CashReturn input, CancellationToken ct) =>
        HandleResult(await service.ReturnCash(id, input, ct));

    [HttpPatch("~/api/v{version:apiVersion}/admin/cohorts/{cohortId:guid}/trial"), HasPermission(Permissions.CohortsWrite)]
    [ProducesResponseType<TrialSetting>(200)]
    public async Task<IActionResult> Trial(Guid cohortId, TrialSetting input, CancellationToken ct) =>
        HandleResult(await service.SetTrial(cohortId, input, ct));

}
