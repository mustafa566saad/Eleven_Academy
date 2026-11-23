using Eleven.Domain.Attendance;
using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public sealed class AttendanceRecord : ISoftDeletable
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid SessionId { get; set; }
    public Session? Session { get; set; }
    public AttendanceStatus Status { get; set; }
    public string? Notes { get; set; }
    public string MarkedBy { get; set; } = string.Empty;
    public DateTimeOffset MarkedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
