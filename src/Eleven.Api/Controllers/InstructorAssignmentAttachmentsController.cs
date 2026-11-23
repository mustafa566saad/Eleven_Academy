using Eleven.Api.Filters;
using Eleven.Application.Assignments.Commands;
using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Uploads;
using Eleven.Domain.Common;
using Eleven.Domain.Constants;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/instructor/assignments/{id:guid}/attachments")]
public class InstructorAssignmentAttachmentsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpPost]
    [HasPermission(Permissions.AssignmentsManage)]
    [Consumes("multipart/form-data")]
    [UploadRequestLimit(UploadCategory.AssignmentAttachments)]
    [ProducesResponseType(typeof(AssignmentAttachmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Upload(
        Guid id,
        [FromForm] UploadAssignmentAttachmentRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var stream = request.File?.OpenReadStream();
        var command = new AddAssignmentAttachmentCommand(id, stream, request.File?.FileName);
        var result = await dispatcher.SendAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleCommandResult(result);
        }

        return Created(result.Value.FileUrl, result.Value);
    }

    [HttpDelete("{attachmentId:guid}")]
    [HasPermission(Permissions.AssignmentsManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var command = new DeleteAssignmentAttachmentCommand(id, attachmentId);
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

public class UploadAssignmentAttachmentRequest
{
    public IFormFile? File { get; set; }
}
