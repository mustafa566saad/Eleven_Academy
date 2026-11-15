using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Entities;
using Eleven.Domain.Enrollments;
using Eleven.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Eleven.Infrastructure.Catalog.Enrollments;

public class OverdueDetectionService(
    ElevenDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    ILogger<OverdueDetectionService> logger) : IOverdueDetectionService
{
    public async Task<int> MarkOverdueAsync(DateOnly today, CancellationToken cancellationToken = default)
    {
        var now = dateTimeProvider.UtcNowOffset;

        var count = await dbContext.Installments
            .Where(i => i.Status == InstallmentStatus.Pending
                     && i.DueDate < today
                     && i.PaidAmount < i.Amount
                     && (i.Enrollment.Status == EnrollmentStatus.Active || i.Enrollment.Status == EnrollmentStatus.Suspended))
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Status, InstallmentStatus.Overdue)
                .SetProperty(i => i.UpdatedAt, now),
                cancellationToken);

        logger.LogInformation("Marked {Count} installments as Overdue for date {Today}", count, today);
        return count;
    }
}
