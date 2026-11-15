namespace Eleven.Application.Common.Interfaces;

public interface IGraceDaysProvider
{
    Task<int> GetGraceDaysAsync(CancellationToken cancellationToken = default);
}
