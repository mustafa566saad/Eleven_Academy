using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/admin")]
public class AdminCriteriaController(
    IAdminCriterionService criterionService,
    IValidator<CreateCriterionRequest> createValidator,
    IValidator<UpdateCriterionRequest> updateValidator,
    IValidator<ReorderCriteriaRequest> reorderValidator) : BaseApiController
{
    [HttpGet("rubrics/{rubricId:guid}/criteria")]
    [HasPermission(Permissions.RubricsManage)]
    [ProducesResponseType(typeof(IReadOnlyList<CriterionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByRubric(
        [FromRoute] Guid rubricId,
        CancellationToken cancellationToken = default)
    {
        var result = await criterionService.GetByRubricAsync(rubricId, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("rubrics/{rubricId:guid}/criteria")]
    [HasPermission(Permissions.RubricsManage)]
    [ProducesResponseType(typeof(CriterionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create(
        [FromRoute] Guid rubricId,
        [FromBody] CreateCriterionRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ToValidationProblem(validation.Errors);
        }

        var result = await criterionService.CreateAsync(rubricId, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleResult(result);
        }

        return Created($"/api/v1/admin/criteria/{result.Value.Id}", result.Value);
    }

    [HttpGet("criteria/{id:guid}")]
    [HasPermission(Permissions.RubricsManage)]
    [ProducesResponseType(typeof(CriterionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        [FromRoute] Guid id,
        CancellationToken cancellationToken = default)
    {
        var result = await criterionService.GetByIdAsync(id, cancellationToken);
        return HandleResult(result);
    }

    [HttpPut("criteria/{id:guid}")]
    [HasPermission(Permissions.RubricsManage)]
    [ProducesResponseType(typeof(CriterionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateCriterionRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ToValidationProblem(validation.Errors);
        }

        var result = await criterionService.UpdateAsync(id, request, cancellationToken);
        return HandleResult(result);
    }

    [HttpDelete("criteria/{id:guid}")]
    [HasPermission(Permissions.RubricsManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        [FromRoute] Guid id,
        CancellationToken cancellationToken = default)
    {
        var result = await criterionService.DeleteAsync(id, cancellationToken);
        return HandleResult(result);
    }

    [HttpPut("rubrics/{rubricId:guid}/criteria/reorder")]
    [HasPermission(Permissions.RubricsManage)]
    [ProducesResponseType(typeof(IReadOnlyList<CriterionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reorder(
        [FromRoute] Guid rubricId,
        [FromBody] ReorderCriteriaRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await reorderValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ToValidationProblem(validation.Errors);
        }

        var result = await criterionService.ReorderAsync(rubricId, request, cancellationToken);
        return HandleResult(result);
    }

    private IActionResult ToValidationProblem(IEnumerable<FluentValidation.Results.ValidationFailure> failures)
    {
        var modelState = new ModelStateDictionary();
        foreach (var failure in failures)
        {
            modelState.AddModelError(failure.PropertyName, failure.ErrorMessage);
        }

        return ValidationProblem(modelState);
    }
}
