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
[Route("api/v{version:apiVersion}/admin/reports/attendance")]
public class AdminAttendanceReportController(
    IAttendanceReportService attendanceReportService,
    IValidator<AttendanceReportQuery> validator) : BaseApiController
{
    [HttpGet]
    [HasPermission(Permissions.ReportsView)]
    [ProducesResponseType(typeof(AttendanceReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetAttendanceReport(
        [FromQuery] Guid? cohortId = null,
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var query = new AttendanceReportQuery(cohortId, from, to);
        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid)
        {
            return ToValidationProblem(validation.Errors);
        }

        var result = await attendanceReportService.GetAttendanceReportAsync(query, cancellationToken);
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
