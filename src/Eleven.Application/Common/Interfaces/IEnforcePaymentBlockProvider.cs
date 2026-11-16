namespace Eleven.Application.Common.Interfaces;

public interface IEnforcePaymentBlockProvider
{
    Task<bool> IsPaymentBlockEnforcedAsync(CancellationToken cancellationToken = default);
}
