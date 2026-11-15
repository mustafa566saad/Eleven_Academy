namespace Eleven.Application.Common.Interfaces;

public interface IOverdueDetectionService
{
    Task<int> MarkOverdueAsync(DateOnly today, CancellationToken cancellationToken = default);
}
