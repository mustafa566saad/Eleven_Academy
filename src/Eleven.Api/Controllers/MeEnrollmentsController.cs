using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Me.Enrollments.DTOs;
using Eleven.Application.Me.Enrollments.Queries;
using Eleven.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me")]
public class MeEnrollmentsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet("enrollments")]
    [ProducesResponseType(typeof(IReadOnlyList<StudentEnrollmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyEnrollments(CancellationToken cancellationToken = default)
    {
        var query = new GetMyEnrollmentsQuery();
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("enrollments/{id:guid}/installments")]
    [ProducesResponseType(typeof(StudentEnrollmentInstallmentsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyEnrollmentInstallments(
        [FromRoute] Guid id,
        CancellationToken cancellationToken = default)
    {
        var query = new GetMyEnrollmentInstallmentsQuery(id);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("payments")]
    [ProducesResponseType(typeof(PagedResult<StudentPaymentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyPayments(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetMyPaymentsQuery(page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
    }

    private IActionResult HandleCommandResult<T>(Result<T> result)
    {
        if (result.Error.Type == ErrorType.Validation && result.Error.Code == "Validation.Failed")
        {
            var modelState = new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary();
            var parts = result.Error.Description.Split("; ");
            foreach (var part in parts)
            {
                var kvp = part.Split(": ", 2);
                if (kvp.Length == 2)
                {
                    modelState.AddModelError(kvp[0], kvp[1]);
                }
                else
                {
                    modelState.AddModelError(string.Empty, part);
                }
            }

            return ValidationProblem(modelState);
        }

        return HandleResult(result);
    }
}
