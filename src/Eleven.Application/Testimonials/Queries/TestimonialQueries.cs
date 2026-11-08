using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Testimonials.DTOs;
using Eleven.Domain.Common;

namespace Eleven.Application.Testimonials.Queries;

public record GetTestimonialsQuery : IQuery<IReadOnlyList<TestimonialDto>>;

public class GetTestimonialsQueryHandler : IQueryHandler<GetTestimonialsQuery, IReadOnlyList<TestimonialDto>>
{
    private readonly ITestimonialService _testimonialService;

    public GetTestimonialsQueryHandler(ITestimonialService testimonialService)
    {
        _testimonialService = testimonialService;
    }

    public async Task<Result<IReadOnlyList<TestimonialDto>>> HandleAsync(GetTestimonialsQuery query, CancellationToken cancellationToken = default)
    {
        var items = await _testimonialService.GetAllAsync(cancellationToken);
        return Result<IReadOnlyList<TestimonialDto>>.Success(items);
    }
}

public record GetTestimonialByIdQuery(Guid Id) : IQuery<TestimonialDto>;

public class GetTestimonialByIdQueryHandler : IQueryHandler<GetTestimonialByIdQuery, TestimonialDto>
{
    private readonly ITestimonialService _testimonialService;

    public GetTestimonialByIdQueryHandler(ITestimonialService testimonialService)
    {
        _testimonialService = testimonialService;
    }

    public async Task<Result<TestimonialDto>> HandleAsync(GetTestimonialByIdQuery query, CancellationToken cancellationToken = default)
    {
        var item = await _testimonialService.GetByIdAsync(query.Id, language: null, cancellationToken);
        if (item is null)
        {
            return Result<TestimonialDto>.Failure(Error.NotFound("Testimonial.NotFound", $"Testimonial with ID '{query.Id}' was not found."));
        }

        return Result<TestimonialDto>.Success(item);
    }
}

public record GetPublicTestimonialsQuery : IQuery<IReadOnlyList<TestimonialDto>>;

public class GetPublicTestimonialsQueryHandler : IQueryHandler<GetPublicTestimonialsQuery, IReadOnlyList<TestimonialDto>>
{
    private readonly ITestimonialService _testimonialService;
    private readonly ILanguageContext _languageContext;

    public GetPublicTestimonialsQueryHandler(
        ITestimonialService testimonialService,
        ILanguageContext languageContext)
    {
        _testimonialService = testimonialService;
        _languageContext = languageContext;
    }

    public async Task<Result<IReadOnlyList<TestimonialDto>>> HandleAsync(GetPublicTestimonialsQuery query, CancellationToken cancellationToken = default)
    {
        var items = await _testimonialService.GetPublicAsync(_languageContext.Language, cancellationToken);
        return Result<IReadOnlyList<TestimonialDto>>.Success(items);
    }
}
