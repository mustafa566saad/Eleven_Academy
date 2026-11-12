using Eleven.Application.Recordings.DTOs;
using Eleven.Domain.Entities;

namespace Eleven.Application.Recordings.Mappers;

public static class RecordingMapper
{
    public static AdminRecordingDto ToAdminDto(Recording recording)
    {
        return new AdminRecordingDto(
            recording.Id,
            recording.SessionId,
            recording.Url,
            recording.StorageKey,
            recording.DurationSeconds,
            recording.CreatedAt,
            recording.UpdatedAt);
    }
}
