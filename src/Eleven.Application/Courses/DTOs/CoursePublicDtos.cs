namespace Eleven.Application.Courses.DTOs;

/// <summary>
/// Public representation of a course for catalog listing.
/// </summary>
public record CourseDto(
    Guid Id,
    string Slug,
    string Title,
    string? ShortDescription,
    string? Description,
    string? ThumbnailUrl,
    int DisplayOrder);

/// <summary>
/// Public representation of an instructor assigned to a course.
/// </summary>
public record CourseInstructorPublicDto(
    Guid InstructorId,
    string Name,
    string? PhotoUrl,
    int DisplayOrder,
    bool IsPrimary);

/// <summary>
/// Public detailed representation of a course including active instructors and curriculum details.
/// </summary>
public record CourseDetailDto(
    Guid Id,
    string Slug,
    string Title,
    string Description,
    string? ShortDescription,
    string? WhatYouLearn,
    string? ThumbnailUrl,
    int DisplayOrder,
    IReadOnlyList<CourseInstructorPublicDto> Instructors);
