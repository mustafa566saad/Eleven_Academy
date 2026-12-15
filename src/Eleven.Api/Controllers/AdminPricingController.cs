using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Pricing.Preview.Commands;
using Eleven.Application.Pricing.Preview.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/pricing")]
public class AdminPricingController(IDispatcher dispatcher) : BaseApiController
{
    [HttpPost("calculate")]
    [HasPermission(Permissions.PricingRead)]
    [ProducesResponseType(typeof(PriceBreakdown), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Calculate(
        [FromBody] CalculatePriceRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new CalculatePriceCommand(request);
        var result = await dispatcher.SendAsync(command, cancellationToken);
        return HandleCommandResult(result);
    }

    private IActionResult HandleCommandResult<T>(Result<T> result)
    {
        if (result.IsSuccess)
        {
            return Ok(result.Value);
        }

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
