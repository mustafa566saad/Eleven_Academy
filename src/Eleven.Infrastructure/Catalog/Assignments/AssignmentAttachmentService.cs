using Eleven.Application.Assignments.DTOs;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Common.Uploads;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Eleven.Infrastructure.Catalog.Assignments;

public class AssignmentAttachmentService(
    ElevenDbContext dbContext,
    IInstructorOwnershipService ownershipService,
    IUploadService uploadService,
    IOptions<UploadPolicyOptions> uploadPolicyOptions,
    IDateTimeProvider dateTimeProvider,
    ILogger<AssignmentAttachmentService> logger) : IAssignmentAttachmentService
{
    public async Task<Result<AssignmentAttachmentDto>> AddAttachmentAsync(
        Guid assignmentId,
        Stream fileStream,
        string fileName,
        CancellationToken ct = default)
    {
        var assignment = await dbContext.Assignments
            .AsNoTracking()
            .Where(a => a.Id == assignmentId)
            .Select(a => new { a.Id, a.CohortId })
            .FirstOrDefaultAsync(ct);

        if (assignment is null)
        {
            return Result.Failure<AssignmentAttachmentDto>(
                Error.NotFound("Assignment.NotFound", $"Assignment '{assignmentId}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(assignment.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return Result.Failure<AssignmentAttachmentDto>(authResult.Error);
        }

        var maxFiles = uploadPolicyOptions.Value.GetPolicy(UploadCategory.AssignmentAttachments).MaxFiles;
        var existingCount = await dbContext.AssignmentAttachments
            .AsNoTracking()
            .CountAsync(att => att.AssignmentId == assignmentId && !att.IsDeleted, ct);

        if (existingCount >= maxFiles)
        {
            return Result.Failure<AssignmentAttachmentDto>(
                Error.Conflict(
                    "Assignment.TooManyAttachments",
                    $"An assignment cannot have more than {maxFiles} attachments."));
        }

        var uploadResult = await uploadService.SaveAsync(
            UploadCategory.AssignmentAttachments,
            $"private/assignments/{assignmentId}",
            fileStream,
            fileName,
            ct);

        if (!uploadResult.IsSuccess)
        {
            return Result.Failure<AssignmentAttachmentDto>(uploadResult.Error);
        }

        var stored = uploadResult.Value;

        try
        {
            var attachment = new AssignmentAttachment
            {
                Id = Guid.NewGuid(),
                AssignmentId = assignmentId,
                FileKey = stored.Key,
                OriginalFileName = stored.OriginalFileName,
                SizeBytes = stored.SizeBytes,
                CreatedAt = dateTimeProvider.UtcNowOffset
            };

            dbContext.AssignmentAttachments.Add(attachment);
            await dbContext.SaveChangesAsync(ct);

            logger.LogInformation(
                "Added attachment {AttachmentId} to assignment {AssignmentId}",
                attachment.Id,
                assignmentId);

            return Result.Success(new AssignmentAttachmentDto(
                attachment.Id,
                attachment.OriginalFileName,
                attachment.SizeBytes,
                $"/api/v1/files/{attachment.FileKey}",
                attachment.CreatedAt));
        }
        catch
        {
            await uploadService.DeleteAsync([stored.Key], CancellationToken.None);
            throw;
        }
    }

    public async Task<Result> DeleteAttachmentAsync(
        Guid assignmentId,
        Guid attachmentId,
        CancellationToken ct = default)
    {
        var assignment = await dbContext.Assignments
            .AsNoTracking()
            .Where(a => a.Id == assignmentId)
            .Select(a => new { a.Id, a.CohortId })
            .FirstOrDefaultAsync(ct);

        if (assignment is null)
        {
            return Result.Failure(
                Error.NotFound("Assignment.NotFound", $"Assignment '{assignmentId}' was not found."));
        }

        var authResult = await ownershipService.EnsureCanManageCohortAsync(assignment.CohortId, ct);
        if (!authResult.IsSuccess)
        {
            return authResult;
        }

        var attachment = await dbContext.AssignmentAttachments
            .FirstOrDefaultAsync(att => att.Id == attachmentId && att.AssignmentId == assignmentId, ct);

        if (attachment is null)
        {
            return Result.Failure(
                Error.NotFound("AssignmentAttachment.NotFound", $"Attachment '{attachmentId}' was not found."));
        }

        var fileKey = attachment.FileKey;
        attachment.IsDeleted = true;
        attachment.DeletedAt = dateTimeProvider.UtcNowOffset;

        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation(
            "Soft-deleted attachment {AttachmentId} from assignment {AssignmentId}",
            attachmentId,
            assignmentId);

        await uploadService.DeleteAsync([fileKey], ct);

        return Result.Success();
    }
}
