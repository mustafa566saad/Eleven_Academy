using Eleven.Application.Admissions;
using Eleven.Application.Admissions.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Admissions;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[AllowAnonymous]
[Route("api/v{version:apiVersion}/")]
[ProducesResponseType<ValidationProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(409)]
[ProducesResponseType<ProblemDetails>(404)]
public sealed class AdmissionsCatalogController(IAdmissions service) : BaseApiController
{
    [HttpGet("courses/{courseId:guid}/available-cohorts")]
    [ProducesResponseType<PagedResult<AvailableCohort>>(200)]
    public async Task<IActionResult> Cohorts(Guid courseId, CancellationToken ct, int page = 1, int pageSize = 10) =>
        HandleResult(await service.Cohorts(courseId, page, pageSize, ct));

    [HttpGet("courses/{courseId:guid}/pricing-plans")]
    [ProducesResponseType<PagedResult<PublicPlan>>(200)]
    public async Task<IActionResult> Plans(Guid courseId, CancellationToken ct, int page = 1, int pageSize = 10) =>
        HandleResult(await service.Plans(courseId, page, pageSize, ct));

    [HttpGet("packages")]
    [ProducesResponseType<PagedResult<PublicPackage>>(200)]
    public async Task<IActionResult> Packages(CancellationToken ct, int page = 1, int pageSize = 10) =>
        HandleResult(await service.Packages(page, pageSize, ct));

}
