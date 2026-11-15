using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Payments.Record;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin")]
public class AdminPaymentsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpPost("enrollments/{id:guid}/payments")]
    [HasPermission(Permissions.PaymentsWrite)]
    [ProducesResponseType(typeof(RecordCashPaymentResult), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(RecordCashPaymentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RecordCashPayment(
        Guid id,
        [FromBody] RecordPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new RecordCashPaymentCommand(
            id,
            request.Amount,
            request.TargetInstallmentId,
            request.ReceivedAt,
            request.Notes,
            request.ClientRequestId);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        if (!result.Value.IsCreated)
        {
            return Ok(result.Value);
        }

        return Created(
            $"/api/v1/admin/enrollments/{id}/payments/{result.Value.Payment.Id}",
            result.Value);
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
