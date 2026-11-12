using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Pricing.Packages.Commands;
using Eleven.Application.Pricing.Packages.DTOs;
using Eleven.Application.Pricing.Packages.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/pricing/packages")]
public class AdminPackagesController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet]
    [HasPermission(Permissions.PricingRead)]
    [ProducesResponseType(typeof(PagedResult<AdminPackageDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] bool? isActive,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAdminPackagesQuery(isActive, page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.PricingRead)]
    [ProducesResponseType(typeof(AdminPackageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken = default)
    {
        var query = new GetAdminPackageByIdQuery(id);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost]
    [HasPermission(Permissions.PricingWrite)]
    [ProducesResponseType(typeof(AdminPackageDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(
        [FromBody] CreatePackageRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new CreatePackageCommand(
            request.Slug,
            request.Price,
            request.IsActive,
            request.DisplayOrder,
            request.Translations);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.PricingWrite)]
    [ProducesResponseType(typeof(AdminPackageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdatePackageRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new UpdatePackageCommand(
            id,
            request.Slug,
            request.Price,
            request.IsActive,
            request.DisplayOrder,
            request.Translations);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        return HandleCommandResult(result);
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.PricingDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var command = new DeletePackageCommand(id);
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
