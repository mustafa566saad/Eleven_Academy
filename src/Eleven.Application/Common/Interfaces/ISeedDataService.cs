namespace Eleven.Application.Common.Interfaces;

public interface ISeedDataService
{
    Task SeedDemoDataAsync(CancellationToken ct = default);
}
