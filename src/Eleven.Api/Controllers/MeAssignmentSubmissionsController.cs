using Eleven.Api.Filters;
using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Uploads;
using Eleven.Application.Me.Assignments.DTOs;
using Eleven.Application.Submissions.Submit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Authorize]
[Route("api/v{version:apiVersion}/me/assignments")]
public class MeAssignmentSubmissionsController(IDispatcher dispatcher) : BaseApiController
{
    [HttpPost("{id:guid}/submissions")]
    [Consumes("multipart/form-data")]
    [UploadRequestLimit(UploadCategory.SubmissionAttachments)]
    [ProducesResponseType(typeof(StudentSubmissionDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Submit(
        [FromRoute] Guid id,
        [FromForm] SubmitAssignmentFormRequest request,
        CancellationToken cancellationToken = default)
    {
        var openedStreams = new List<Stream>();
        try
        {
            var files = new List<SubmissionUploadFile>();
            if (request.Files is not null)
            {
                foreach (var formFile in request.Files)
                {
                    if (formFile is null)
                    {
                        continue;
                    }

                    var stream = formFile.OpenReadStream();
                    openedStreams.Add(stream);
                    files.Add(new SubmissionUploadFile(stream, formFile.FileName));
                }
            }

            var command = new SubmitSubmissionCommand(
                id,
                new SubmitSubmissionRequest(request.ResponseText, files));

            var result = await dispatcher.SendAsync(command, cancellationToken);
            if (!result.IsSuccess)
            {
                return HandleResult(result);
            }

            return Created($"/api/v1/me/submissions/{result.Value.Id}", result.Value);
        }
        finally
        {
            foreach (var stream in openedStreams)
            {
                await stream.DisposeAsync();
            }
        }
    }
}

public class SubmitAssignmentFormRequest
{
    public string? ResponseText { get; set; }
    public List<IFormFile>? Files { get; set; }
}
