using Eleven.Application.Common.Interfaces;
using Eleven.Application.Pricing.Discounts.Mappers;
using Eleven.Domain.Entities;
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
public class AdminDiscountsController(IDispatcher dispatcher, IDiscountService service) : BaseApiController
{
    [HttpGet]
    [HasPermission(Permissions.PricingRead)]
    [ProducesResponseType(typeof(PagedResult<AdminDiscountDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] bool? isActive,
        [FromQuery] DiscountType? type,
        [FromQuery] string? code,
        [FromQuery] Eleven.Domain.Enums.DiscountScope? scope, [FromQuery] bool? available,
        [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to, [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new GetAdminDiscountsQuery(isActive, type, search ?? code, page, pageSize, scope, available, from, to);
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
        var result = await service.SaveAsync(null, request, null, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(result);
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
        return HandleResult(await service.SaveAsync(id, DiscountMapper.ToCreate(request), null, cancellationToken));
    }

    [HttpPatch("{id:guid}"), HasPermission(Permissions.PricingWrite)]
    [ProducesResponseType<AdminDiscountDto>(200)]
    public async Task<IActionResult> Patch(Guid id, DiscountPatch request, CancellationToken ct) =>
        HandleResult(await service.SaveAsync(id, null, request, ct));

    [HttpPatch("{id:guid}/status"), HasPermission(Permissions.PricingWrite)]
    [ProducesResponseType<AdminDiscountDto>(200)]
    public async Task<IActionResult> Status(Guid id, DiscountStatus request, CancellationToken ct) =>
        HandleResult(await service.SaveAsync(id, null, new(request.Version, IsActive: request.IsActive), ct));

    [HttpGet("{id:guid}/statistics"), HasPermission(Permissions.PromotionsReports)]
    [ProducesResponseType<PromotionStatistics>(200)]
    public async Task<IActionResult> Stats(Guid id, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) =>
        HandleResult(await service.StatsAsync(id, from, to, ct));

    [HttpGet("{id:guid}/redemptions"), HasPermission(Permissions.PromotionsReports)]
    [ProducesResponseType<PagedResult<RedemptionDto>>(200)]
    public async Task<IActionResult> History(Guid id, RedemptionStatus? status, DateTimeOffset? from, DateTimeOffset? to,
        CancellationToken ct, int page = 1, int pageSize = 10) =>
        HandleResult(await service.HistoryAsync(id, status, from, to, page, pageSize, ct));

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

}
