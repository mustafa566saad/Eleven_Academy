namespace Eleven.Domain.Enrollments;

public record ScheduleItem(int Sequence, DateOnly DueDate, decimal Amount);

