using Eleven.Application.Sessions.DTOs;
using Eleven.Domain.Entities;

namespace Eleven.Application.Sessions.Mappers;

public static class SessionMapper
{
    public static AdminSessionDto ToAdminDto(Session s)
    {
        return new AdminSessionDto(
            s.Id,
            s.CohortId,
            s.Title,
            s.Description,
            s.Type,
            s.StartsAt,
            s.EndsAt,
            s.MeetingLink,
            s.Room,
            s.DisplayOrder,
            s.CreatedAt,
            s.UpdatedAt);
    }
}
