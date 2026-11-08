using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Faq.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Faq.Queries;

public record GetFaqItemsQuery : IQuery<IReadOnlyList<FaqItemDto>>;

public class GetFaqItemsQueryHandler : IQueryHandler<GetFaqItemsQuery, IReadOnlyList<FaqItemDto>>
{
    private readonly IFaqService _faqService;

    public GetFaqItemsQueryHandler(IFaqService faqService)
    {
        _faqService = faqService;
    }

    public async Task<Result<IReadOnlyList<FaqItemDto>>> HandleAsync(GetFaqItemsQuery query, CancellationToken cancellationToken = default)
    {
        var items = await _faqService.GetAllAsync(cancellationToken);
        return Result<IReadOnlyList<FaqItemDto>>.Success(items);
    }
}

public record GetFaqItemByIdQuery(Guid Id) : IQuery<FaqItemDto>;

public class GetFaqItemByIdQueryHandler : IQueryHandler<GetFaqItemByIdQuery, FaqItemDto>
{
    private readonly IFaqService _faqService;

    public GetFaqItemByIdQueryHandler(IFaqService faqService)
    {
        _faqService = faqService;
    }

    public async Task<Result<FaqItemDto>> HandleAsync(GetFaqItemByIdQuery query, CancellationToken cancellationToken = default)
    {
        var item = await _faqService.GetByIdAsync(query.Id, language: null, cancellationToken);
        if (item is null)
        {
            return Result<FaqItemDto>.Failure(Error.NotFound("FaqItem.NotFound", $"FAQ item with ID '{query.Id}' was not found."));
        }

        return Result<FaqItemDto>.Success(item);
    }
}

public record GetPublicFaqItemsQuery : IQuery<IReadOnlyList<FaqItemDto>>;

public class GetPublicFaqItemsQueryHandler : IQueryHandler<GetPublicFaqItemsQuery, IReadOnlyList<FaqItemDto>>
{
    private readonly IFaqService _faqService;
    private readonly ILanguageContext _languageContext;

    public GetPublicFaqItemsQueryHandler(
        IFaqService faqService,
        ILanguageContext languageContext)
    {
        _faqService = faqService;
        _languageContext = languageContext;
    }

    public async Task<Result<IReadOnlyList<FaqItemDto>>> HandleAsync(GetPublicFaqItemsQuery query, CancellationToken cancellationToken = default)
    {
        var items = await _faqService.GetPublicAsync(_languageContext.Language, cancellationToken);
        return Result<IReadOnlyList<FaqItemDto>>.Success(items);
    }
}
