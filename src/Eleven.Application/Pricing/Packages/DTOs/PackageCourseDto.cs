namespace Eleven.Application.Pricing.Packages.DTOs;

public record PackageCourseDto(
    Guid CourseId,
    string Slug,
    string Title,
    int DisplayOrder);
