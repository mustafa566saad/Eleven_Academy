using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Domain.Common;

namespace Eleven.Application.Testimonials.Commands;

public record DeleteTestimonialCommand(Guid Id) : ICommand<bool>;

public class DeleteTestimonialCommandHandler : ICommandHandler<DeleteTestimonialCommand, bool>
{
    private readonly ITestimonialService _testimonialService;

    public DeleteTestimonialCommandHandler(ITestimonialService testimonialService)
    {
        _testimonialService = testimonialService;
    }

    public async Task<Result<bool>> HandleAsync(DeleteTestimonialCommand command, CancellationToken cancellationToken = default)
    {
        var result = await _testimonialService.DeleteAsync(command.Id, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<bool>.Failure(result.Error);
        }

        return Result<bool>.Success(true);
    }
}
