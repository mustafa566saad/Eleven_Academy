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
[Route("api/v{version:apiVersion}/admin/pricing/packages/{id:guid}/courses")]
public class AdminPackageCoursesController(IDispatcher dispatcher) : BaseApiController
{
    [HttpGet]
    [HasPermission(Permissions.PricingRead)]
    [ProducesResponseType(typeof(IReadOnlyList<PackageCourseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCourses(Guid id, CancellationToken cancellationToken = default)
    {
        var query = new GetPackageCoursesQuery(id);
        var result = await dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpPut]
    [HasPermission(Permissions.PricingWrite)]
    [ProducesResponseType(typeof(IReadOnlyList<PackageCourseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AssignCourses(
        Guid id,
        [FromBody] IReadOnlyList<Guid> courseIds,
        CancellationToken cancellationToken = default)
    {
        var command = new AssignPackageCoursesCommand(id, courseIds ?? []);
        var result = await dispatcher.SendAsync(command, cancellationToken);
        return HandleCommandResult(result);
    }

    private IActionResult HandleCommandResult<T>(Result<T> result)
    {
        if (result.IsSuccess)
        {
            return Ok(result.Value);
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
