using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Pricing.Plans.Commands;
using Eleven.Application.Pricing.Plans.DTOs;
using Eleven.Application.Pricing.Plans.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Pricing;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/pricing/plans")]
public class AdminPricingPlansController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet]
    [HasPermission(Permissions.PricingRead)]
    [ProducesResponseType(typeof(PagedResult<AdminPricingPlanDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] Guid? courseId,
        [FromQuery] PricingPlanType? type,
        [FromQuery] bool? isActive,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAdminPricingPlansQuery(courseId, type, isActive, page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.PricingRead)]
    [ProducesResponseType(typeof(AdminPricingPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken = default)
    {
        var query = new GetAdminPricingPlanByIdQuery(id);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost]
    [HasPermission(Permissions.PricingWrite)]
    [ProducesResponseType(typeof(AdminPricingPlanDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(
        [FromBody] CreatePricingPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        var installmentsCount = request.InstallmentsCount ?? (request.Type == PricingPlanType.Full ? 1 : 0);

        var command = new CreatePricingPlanCommand(
            request.CourseId,
            request.Name,
            request.Type,
            request.Price,
            request.DiscountedPrice,
            installmentsCount,
            request.InstallmentAmount,
            request.DueDayOfMonth,
            request.IsActive,
            request.StartsAt,
            request.EndsAt);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.PricingWrite)]
    [ProducesResponseType(typeof(AdminPricingPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdatePricingPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        var installmentsCount = request.InstallmentsCount ?? (request.Type == PricingPlanType.Full ? 1 : 0);

        var command = new UpdatePricingPlanCommand(
            id,
            request.CourseId,
            request.Name,
            request.Type,
            request.Price,
            request.DiscountedPrice,
            installmentsCount,
            request.InstallmentAmount,
            request.DueDayOfMonth,
            request.IsActive,
            request.StartsAt,
            request.EndsAt);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        return HandleCommandResult(result);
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

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.PricingDelete)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var command = new DeletePricingPlanCommand(id);
        var result = await dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }
}
