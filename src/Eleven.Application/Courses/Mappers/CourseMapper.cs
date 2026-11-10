using Eleven.Application.Courses.DTOs;
using Eleven.Domain.Entities;
using Riok.Mapperly.Abstractions;

namespace Eleven.Application.Courses.Mappers;

[Mapper]
public static partial class CourseMapper
{
    [MapperIgnoreSource(nameof(CourseTranslation.Id))]
    [MapperIgnoreSource(nameof(CourseTranslation.CourseId))]
    [MapperIgnoreSource(nameof(CourseTranslation.Course))]
    public static partial CourseTranslationDto ToTranslationDto(CourseTranslation translation);

    public static AdminCourseDto ToAdminDto(Course course)
    {
        var thumbnailUrl = !string.IsNullOrWhiteSpace(course.ThumbnailKey)
            ? $"/api/v1/files/{course.ThumbnailKey}"
            : null;

        var translations = course.Translations
            .Select(ToTranslationDto)
            .ToList();

        return new AdminCourseDto(
            course.Id,
            course.Slug,
            course.ThumbnailKey,
            thumbnailUrl,
            course.DisplayOrder,
            course.IsPublished,
            course.CreatedAt,
            course.UpdatedAt,
            translations);
    }
}

