using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Faq.Commands;

public record DeleteFaqItemCommand(Guid Id) : ICommand<bool>;

public class DeleteFaqItemCommandHandler : ICommandHandler<DeleteFaqItemCommand, bool>
{
    private readonly IFaqService _faqService;

    public DeleteFaqItemCommandHandler(IFaqService faqService)
    {
        _faqService = faqService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteFaqItemCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _faqService.DeleteAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}
