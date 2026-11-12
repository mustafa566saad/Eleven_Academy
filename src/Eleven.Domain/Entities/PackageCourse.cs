namespace Eleven.Domain.Entities;

public class PackageCourse
{
    public Guid PackageId { get; set; }
    public Package? Package { get; set; }
    public Guid CourseId { get; set; }
    public Course? Course { get; set; }
    public int DisplayOrder { get; set; }
}

