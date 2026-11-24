using Eleven.Domain.Notifications;

namespace Eleven.Application.Notifications.DTOs;

public sealed record AdminAnnouncementsQuery(
    bool? IsPublished = null,
    AnnouncementAudienceType? AudienceType = null,
    int Page = 1,
    int PageSize = 20);

public sealed record AnnouncementResponse(
    Guid Id,
    string Title,
    string Body,
    AnnouncementAudienceType AudienceType,
    Guid? AudienceCohortId,
    string? AudienceRoleName,
    bool IsPublished,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record CreateAnnouncementRequest(
    string? Title,
    string? Body,
    AnnouncementAudienceType AudienceType,
    Guid? AudienceCohortId = null,
    string? AudienceRoleName = null);

public sealed record UpdateAnnouncementRequest(
    string? Title,
    string? Body,
    AnnouncementAudienceType AudienceType,
    Guid? AudienceCohortId = null,
    string? AudienceRoleName = null);
