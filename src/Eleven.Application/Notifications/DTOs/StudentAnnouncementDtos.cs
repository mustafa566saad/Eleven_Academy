using Eleven.Domain.Notifications;

namespace Eleven.Application.Notifications.DTOs;

public sealed record StudentAnnouncementItemDto(
    Guid Id,
    string Title,
    string Body,
    AnnouncementAudienceType AudienceType,
    Guid? AudienceCohortId,
    string? AudienceRoleName,
    DateTimeOffset? PublishedAt);

public sealed record StudentAnnouncementsQuery(
    Guid? CohortId = null,
    int Page = 1,
    int PageSize = 20);
