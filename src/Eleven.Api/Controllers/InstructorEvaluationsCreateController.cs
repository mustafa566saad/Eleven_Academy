using Eleven.Application.Evaluations.DTOs;
using Eleven.Application.Evaluations.Interfaces;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/instructor")]
public class InstructorEvaluationsCreateController(
    ICreateEvaluationService createEvaluationService,
    IValidator<CreateEvaluationRequest> validator) : BaseApiController
{
    [HttpPost("evaluations")]
    [HasPermission(Permissions.EvaluationsManage)]
    [ProducesResponseType(typeof(EvaluationDetailResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateEvaluationRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            var modelState = new ModelStateDictionary();
            foreach (var failure in validation.Errors)
            {
                modelState.AddModelError(failure.PropertyName, failure.ErrorMessage);
            }

            return ValidationProblem(modelState);
        }

        var result = await createEvaluationService.CreateAsync(request, cancellationToken);
        if (!result.IsSuccess)
        {
            if (result.Error.Type == ErrorType.Validation && result.Error.Code == "Validation.Failed")
            {
                var modelState = new ModelStateDictionary();
                foreach (var part in result.Error.Description.Split("; "))
                {
                    var kvp = part.Split(": ", 2);
                    modelState.AddModelError(kvp.Length == 2 ? kvp[0] : string.Empty, kvp.Length == 2 ? kvp[1] : part);
                }

                return ValidationProblem(modelState);
            }

            return HandleResult(result);
        }

        return Created($"/api/v1/instructor/evaluations/{result.Value.Id}", result.Value);
    }
}
