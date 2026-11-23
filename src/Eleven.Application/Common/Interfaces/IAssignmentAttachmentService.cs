using Eleven.Application.Assignments.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Common.Interfaces;

public interface IAssignmentAttachmentService
{
    Task<Result<AssignmentAttachmentDto>> AddAttachmentAsync(
        Guid assignmentId,
        Stream fileStream,
        string fileName,
        CancellationToken ct = default);

    Task<Result> DeleteAttachmentAsync(
        Guid assignmentId,
        Guid attachmentId,
        CancellationToken ct = default);
}
