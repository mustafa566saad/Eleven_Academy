using Eleven.Application.Admissions;
using Eleven.Application.Admissions.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Admissions;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize(Roles = Roles.Student)]
[Route("api/v{version:apiVersion}/me/enrollment-requests")]
[ProducesResponseType<ValidationProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(409)]
[ProducesResponseType<ProblemDetails>(404)]
public sealed class MeEnrollmentRequestsController(IAdmissions service) : BaseApiController
{
    [HttpPost("preview")]
    [ProducesResponseType<Quote>(200)]
    public async Task<IActionResult> Preview(Selection input, CancellationToken ct) =>
        HandleResult(await service.Preview(input, ct));

    [HttpPost]
    [ProducesResponseType<RequestDetail>(200)]
    public async Task<IActionResult> Submit(Submission input, CancellationToken ct) =>
        HandleResult(await service.Submit(input, null, ct));

    [HttpGet]
    [ProducesResponseType<PagedResult<RequestSummary>>(200)]
    public async Task<IActionResult> List(EnrollmentRequestStatus? status, CancellationToken ct, int page = 1, int pageSize = 10) =>
        HandleResult(await service.MyList(status, page, pageSize, ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<RequestDetail>(200)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        HandleResult(await service.Mine(id, ct));

    [HttpPatch("{id:guid}/cancel")]
    [ProducesResponseType<RequestDetail>(200)]
    public async Task<IActionResult> Cancel(Guid id, Cancellation input, CancellationToken ct) =>
        HandleResult(await service.Cancel(id, input, ct));

    [HttpPatch("{id:guid}/reconfirm")]
    [ProducesResponseType<RequestDetail>(200)]
    public async Task<IActionResult> Reconfirm(Guid id, Submission input, CancellationToken ct) =>
        HandleResult(await service.Submit(input, id, ct));

}
