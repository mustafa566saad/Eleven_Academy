using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.SiteSettings.Commands;

public record DeleteSiteSettingCommand(string Key) : ICommand<bool>;

public class DeleteSiteSettingCommandHandler : ICommandHandler<DeleteSiteSettingCommand, bool>
{
    private readonly ISiteSettingService _siteSettingService;

    public DeleteSiteSettingCommandHandler(ISiteSettingService siteSettingService)
    {
        _siteSettingService = siteSettingService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteSiteSettingCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _siteSettingService.DeleteAsync(command.Key, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}

