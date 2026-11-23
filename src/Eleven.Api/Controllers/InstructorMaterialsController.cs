using Eleven.Api.Filters;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Uploads;
using Eleven.Application.Materials.Commands;
using Eleven.Application.Materials.DTOs;
using Eleven.Application.Materials.Queries;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Domain.Enums;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/instructor")]
public class InstructorMaterialsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpPost("cohorts/{cohortId:guid}/materials")]
    [HasPermission(Permissions.MaterialsManage)]
    [Consumes("multipart/form-data")]
    [UploadRequestLimit(UploadCategory.Materials)]
    [ProducesResponseType(typeof(MaterialDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create(
        Guid cohortId,
        [FromForm] UploadMaterialRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var stream = request.File?.OpenReadStream();
        var command = new CreateMaterialCommand(
            cohortId,
            request.Title ?? string.Empty,
            request.Description,
            request.Type,
            stream,
            request.File?.FileName);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Created($"/api/v1/instructor/materials/{result.Value.Id}", result.Value);
    }

    [HttpGet("cohorts/{cohortId:guid}/materials")]
    [HasPermission(Permissions.MaterialsManage)]
    [ProducesResponseType(typeof(PagedResult<MaterialDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByCohort(
        Guid cohortId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new GetCohortMaterialsQuery(cohortId, page, pageSize);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
    }

    [HttpPut("materials/{id:guid}")]
    [HasPermission(Permissions.MaterialsManage)]
    [ProducesResponseType(typeof(MaterialDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateMetadata(
        Guid id,
        [FromBody] UpdateMaterialRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new UpdateMaterialCommand(
            id,
            request.Title ?? string.Empty,
            request.Description,
            request.Type,
            request.DisplayOrder);

        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Ok(result.Value);
    }

    [HttpDelete("materials/{id:guid}")]
    [HasPermission(Permissions.MaterialsManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var command = new DeleteMaterialCommand(id);
        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return NoContent();
    }

    private IActionResult HandleCommandResult<T>(Result<T> result)
    {
        if (result.Error.Type == ErrorType.Validation && result.Error.Code == "Validation.Failed")
        {
            var modelState = new ModelStateDictionary();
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

public class UploadMaterialRequest
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public MaterialType Type { get; set; } = MaterialType.Document;
    public IFormFile? File { get; set; }
}

public record UpdateMaterialRequest(
    string? Title,
    string? Description,
    MaterialType Type,
    int DisplayOrder);
