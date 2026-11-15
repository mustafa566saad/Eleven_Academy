using Eleven.Domain.Enums;

namespace Eleven.Application.Me.Cohorts.DTOs;

public record StudentCohortSessionDto(
    Guid Id,
    Guid CohortId,
    string Title,
    string? Description,
    SessionType Type,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? MeetingLink,
    string? Room,
    int DisplayOrder);
