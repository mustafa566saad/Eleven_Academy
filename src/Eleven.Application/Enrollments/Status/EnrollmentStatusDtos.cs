using System.Text.Json.Serialization;
using Eleven.Domain.Enrollments;

namespace Eleven.Application.Enrollments.Status;

public record ChangeEnrollmentStatusRequest(
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    EnrollmentAction Action,
    string? Reason = null);
