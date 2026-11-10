namespace Eleven.Domain.Entities;

public class CourseInstructor
{
    public Guid CourseId { get; set; }
    public Course? Course { get; set; }
    public Guid InstructorId { get; set; }
    public Instructor? Instructor { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsPrimary { get; set; }
}

