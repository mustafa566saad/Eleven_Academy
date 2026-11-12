using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Pricing.Discounts.Commands;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Application.Pricing.Discounts.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/pricing/discounts")]
public class AdminDiscountsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet]
    [HasPermission(Permissions.PricingRead)]
    [ProducesResponseType(typeof(PagedResult<AdminDiscountDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] bool? isActive,
        [FromQuery] DiscountType? type,
        [FromQuery] string? code,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAdminDiscountsQuery(isActive, type, code, page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.PricingRead)]
    [ProducesResponseType(typeof(AdminDiscountDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken = default)
    {
        var query = new GetAdminDiscountByIdQuery(id);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost]
    [HasPermission(Permissions.PricingWrite)]
    [ProducesResponseType(typeof(AdminDiscountDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateDiscountRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new CreateDiscountCommand(
            request.Code,
            request.Name,
            request.Type,
            request.Value,
            request.Scope,
            request.ScopeEntityId,
            request.GlobalLimit,
            request.PerUserLimit,
            request.StartsAt,
            request.EndsAt,
            request.IsActive,
            request.Stacking);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.PricingWrite)]
    [ProducesResponseType(typeof(AdminDiscountDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateDiscountRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new UpdateDiscountCommand(
            id,
            request.Code,
            request.Name,
            request.Type,
            request.Value,
            request.Scope,
            request.ScopeEntityId,
            request.GlobalLimit,
            request.PerUserLimit,
            request.StartsAt,
            request.EndsAt,
            request.IsActive,
            request.Stacking);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        return HandleCommandResult(result);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.PricingDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var command = new DeleteDiscountCommand(id);
        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }

    private IActionResult HandleCommandResult<T>(Result<T> result)
    {
        if (result.IsSuccess)
        {
            return result.Value is null ? NoContent() : Ok(result.Value);
        }

        if (result.Error.Type == ErrorType.Validation)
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
