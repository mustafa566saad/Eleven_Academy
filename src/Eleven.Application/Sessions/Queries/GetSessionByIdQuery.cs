using Eleven.Application.Common.Dispatcher;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Common;
using FluentValidation;

namespace Eleven.Application.Sessions.Queries;

public record GetSessionByIdQuery(Guid Id) : IQuery<AdminSessionDto>;

public class GetSessionByIdQueryValidator : AbstractValidator<GetSessionByIdQuery>
{
    public GetSessionByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Session ID is required.");
    }
}

public class GetSessionByIdQueryHandler : IQueryHandler<GetSessionByIdQuery, AdminSessionDto>
{
    private readonly ISessionService _sessionService;

    public GetSessionByIdQueryHandler(ISessionService sessionService)
    {
        _sessionService = sessionService;
    }

    public async Task<Result<AdminSessionDto>> HandleAsync(
        GetSessionByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        return await _sessionService.GetByIdAsync(query.Id, cancellationToken);
    }
}
