using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Testimonials.Commands;
using Eleven.Application.Testimonials.DTOs;
using Eleven.Application.Testimonials.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin/testimonials")]
public class AdminTestimonialsController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public AdminTestimonialsController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// List all testimonials for administration (including unpublished items and raw translations).
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.TestimonialsManage)]
    [ProducesResponseType(typeof(IReadOnlyList<TestimonialDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var query = new GetTestimonialsQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Get a specific testimonial by its unique identifier.
    /// </summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.TestimonialsManage)]
    [ProducesResponseType(typeof(TestimonialDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var query = new GetTestimonialByIdQuery(id);
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Create a new testimonial with bilingual translations (Arabic is mandatory; English is optional with Arabic fallback).
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.TestimonialsManage)]
    [ProducesResponseType(typeof(TestimonialDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateTestimonialRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateTestimonialCommand(
            request.AuthorName,
            request.PhotoStorageKey,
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
    /// Update an existing testimonial and its translations.
    /// </summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.TestimonialsManage)]
    [ProducesResponseType(typeof(TestimonialDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateTestimonialRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateTestimonialCommand(
            id,
            request.AuthorName,
            request.PhotoStorageKey,
            request.DisplayOrder,
            request.IsPublished,
            request.Translations);

        var result = await _dispatcher.SendAsync(command, cancellationToken);
        return HandleResult(result);
    }

    /// <summary>
    /// Delete a testimonial by its ID.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.TestimonialsManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var command = new DeleteTestimonialCommand(id);
        var result = await _dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(Result.Failure(result.Error));
        }

        return NoContent();
    }
}

public record CreateTestimonialRequest(
    string AuthorName,
    string? PhotoStorageKey,
    int? DisplayOrder,
    bool IsPublished,
    IReadOnlyList<TestimonialTranslationDto> Translations);

public record UpdateTestimonialRequest(
    string AuthorName,
    string? PhotoStorageKey,
    int DisplayOrder,
    bool IsPublished,
    IReadOnlyList<TestimonialTranslationDto> Translations);
