using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Faq.Commands;
using Eleven.Application.Faq.DTOs;
using Eleven.Application.Faq.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/faq")]
public class AdminFaqController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminFaqController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// List all FAQ items for administration (including unpublished items and raw translations).
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.FaqManage)]
    [ProducesResponseType(typeof(IReadOnlyList<FaqItemDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var query = new GetFaqItemsQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Get a specific FAQ item by its unique identifier.
    /// </summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.FaqManage)]
    [ProducesResponseType(typeof(FaqItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var query = new GetFaqItemByIdQuery(id);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Create a new FAQ item with bilingual translations (Arabic is mandatory; English is optional with Arabic fallback).
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.FaqManage)]
    [ProducesResponseType(typeof(FaqItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateFaqItemRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateFaqItemCommand(
            request.DisplayOrder,
            request.IsPublished,
            request.Translations);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(result);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Value.Id }, result.Value);
    }

    /// <summary>
    /// Update an existing FAQ item and its translations.
    /// </summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.FaqManage)]
    [ProducesResponseType(typeof(FaqItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateFaqItemRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateFaqItemCommand(
            id,
            request.DisplayOrder,
            request.IsPublished,
            request.Translations);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete a FAQ item by its ID.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.FaqManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteFaqItemCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }
}

/// <summary>
/// Payload to create a FAQ item.
/// </summary>
/// <param name="DisplayOrder" example="1">Sort display order (null automatically appends at the end).</param>
/// <param name="IsPublished" example="true">Whether publicly visible.</param>
/// <param name="Translations">Localized question and answer list (Arabic 'ar' is required, English 'en' is optional).</param>
public record CreateFaqItemRequest(
    int? DisplayOrder,
    bool IsPublished,
    IReadOnlyList<FaqItemTranslationDto> Translations);

/// <summary>
/// Payload to update an existing FAQ item.
/// </summary>
/// <param name="DisplayOrder" example="1">Sort display order.</param>
/// <param name="IsPublished" example="true">Whether publicly visible.</param>
/// <param name="Translations">Updated localized question and answer list (Arabic 'ar' is required, English 'en' is optional).</param>
public record UpdateFaqItemRequest(
    int DisplayOrder,
    bool IsPublished,
    IReadOnlyList<FaqItemTranslationDto> Translations);
