using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Testimonials.DTOs;
using Eleven.Application.Testimonials.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Eleven.Api.Controllers;

[Route("api/v{version:apiVersion}/testimonials")]
public class TestimonialsController : BaseApiController
{
    private readonly IDispatcher _dispatcher;

    public TestimonialsController(IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Get published testimonials resolved for the requested language, ordered by DisplayOrder.
    /// Priority: ?lang= query param > Accept-Language header > default "ar".
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<TestimonialDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublicTestimonials(CancellationToken cancellationToken)
    {
        var query = new GetPublicTestimonialsQuery();
        var result = await _dispatcher.QueryAsync(query, cancellationToken);
        return HandleResult(result);
    }
}
