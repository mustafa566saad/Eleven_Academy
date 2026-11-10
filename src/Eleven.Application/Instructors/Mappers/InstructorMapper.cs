using Eleven.Application.Instructors.DTOs;
using Eleven.Domain.Common;
using Eleven.Domain.Entities;
using Riok.Mapperly.Abstractions;

namespace Eleven.Application.Instructors.Mappers;

[Mapper]
public static partial class InstructorMapper
{
    [MapperIgnoreSource(nameof(InstructorTranslation.Id))]
    [MapperIgnoreSource(nameof(InstructorTranslation.InstructorId))]
    [MapperIgnoreSource(nameof(InstructorTranslation.Instructor))]
    public static partial InstructorTranslationDto ToTranslationDto(InstructorTranslation translation);

    public static AdminInstructorDto ToAdminDto(Instructor instructor)
    {
        var photoUrl = !string.IsNullOrWhiteSpace(instructor.PhotoKey)
            ? $"/api/v1/files/{instructor.PhotoKey}"
            : null;

        var translations = instructor.Translations
            .Select(ToTranslationDto)
            .ToList();

        return new AdminInstructorDto(
            instructor.Id,
            instructor.UserId,
            instructor.PhotoKey,
            photoUrl,
            instructor.DisplayOrder,
            instructor.IsActive,
            instructor.CreatedAt,
            instructor.UpdatedAt,
            translations);
    }

    public static InstructorDto ToPublicDto(Instructor instructor, string language)
    {
        var translation = instructor.Translations.GetTranslation(language);
        var photoUrl = !string.IsNullOrWhiteSpace(instructor.PhotoKey)
            ? $"/api/v1/files/{instructor.PhotoKey}"
            : null;

        return new InstructorDto(
            instructor.Id,
            translation?.Name ?? string.Empty,
            translation?.Bio,
            translation?.Specialization,
            photoUrl,
            instructor.DisplayOrder);
    }
}
