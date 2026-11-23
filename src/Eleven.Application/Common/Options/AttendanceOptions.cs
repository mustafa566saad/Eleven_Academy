namespace Eleven.Application.Common.Options;

public sealed class AttendanceOptions
{
    public const string SectionName = "Attendance";

    public int InstructorEditWindowDays { get; set; } = 7;
}
