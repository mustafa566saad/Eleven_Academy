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
[Route("api/v{version:apiVersion}/admin/reports/overdue")]
public class AdminOverdueReportController(
    IOverdueReportService overdueReportService,
    IValidator<OverdueReportQuery> validator) : BaseApiController
{
    [HttpGet]
    [HasPermission(Permissions.ReportsView)]
    [ProducesResponseType(typeof(OverdueReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOverdueReport(
        [FromQuery] Guid? cohortId = null,
        [FromQuery] Guid? studentId = null,
        [FromQuery] int? minDaysOverdue = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new OverdueReportQuery(cohortId, studentId, minDaysOverdue, page, pageSize);
        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid)
        {
            return ToValidationProblem(validation.Errors);
        }

        var result = await overdueReportService.GetOverdueReportAsync(query, cancellationToken);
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
