using Eleven.Application.Reports.DTOs;
using Eleven.Application.Reports.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/reports/enrollments")]
public class AdminEnrollmentsReportController(
    IEnrollmentsReportService enrollmentsReportService,
    IValidator<EnrollmentsReportQuery> validator) : BaseApiController
{
    [HttpGet]
    [HasPermission(Permissions.ReportsView)]
    [ProducesResponseType(typeof(EnrollmentsReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetEnrollmentsReport(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] Guid? courseId = null,
        [FromQuery] Guid? cohortId = null,
        CancellationToken cancellationToken = default)
    {
        var query = new EnrollmentsReportQuery(from, to, courseId, cohortId);
        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid)
        {
            return ToValidationProblem(validation.Errors);
        }

        var result = await enrollmentsReportService.GetEnrollmentsReportAsync(query, cancellationToken);
        return HandleResult(result);
    }

    private IActionResult ToValidationProblem(IEnumerable<FluentValidation.Results.ValidationFailure> failures)
    {
        var modelState = new ModelStateDictionary();
        foreach (var failure in failures)
        {
            modelState.AddModelError(failure.PropertyName, failure.ErrorMessage);
        }

        return ValidationProblem(modelState);
    }
}
