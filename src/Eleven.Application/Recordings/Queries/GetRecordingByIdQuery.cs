using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Recordings.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Recordings.Queries;

public record GetRecordingByIdQuery(Guid Id) : IQuery<AdminRecordingDto>;

public class GetRecordingByIdQueryValidator : AbstractValidator<GetRecordingByIdQuery>
{
    public GetRecordingByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Recording ID is required.");
    }
}

public class GetRecordingByIdQueryHandler : IQueryHandler<GetRecordingByIdQuery, AdminRecordingDto>
{
    private readonly IRecordingService _recordingService;

    public GetRecordingByIdQueryHandler(IRecordingService recordingService)
    {
        _recordingService = recordingService;
    }

    public async Task<Result<AdminRecordingDto>> HandleAsync(
        GetRecordingByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        return await _recordingService.GetByIdAsync(query.Id, cancellationToken);
    }
}
