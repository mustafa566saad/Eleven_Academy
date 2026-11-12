using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Recordings.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Recordings.Queries;

public record GetSessionRecordingsQuery(Guid SessionId) : IQuery<IReadOnlyList<AdminRecordingDto>>;

public class GetSessionRecordingsQueryValidator : AbstractValidator<GetSessionRecordingsQuery>
{
    public GetSessionRecordingsQueryValidator()
    {
        RuleFor(x => x.SessionId)
            .NotEmpty().WithMessage("Session ID is required.");
    }
}

public class GetSessionRecordingsQueryHandler : IQueryHandler<GetSessionRecordingsQuery, IReadOnlyList<AdminRecordingDto>>
{
    private readonly IRecordingService _recordingService;

    public GetSessionRecordingsQueryHandler(IRecordingService recordingService)
    {
        _recordingService = recordingService;
    }

    public async Task<Result<IReadOnlyList<AdminRecordingDto>>> HandleAsync(
        GetSessionRecordingsQuery query,
        CancellationToken cancellationToken = default)
    {
        return await _recordingService.GetSessionRecordingsAsync(query.SessionId, cancellationToken);
    }
}
