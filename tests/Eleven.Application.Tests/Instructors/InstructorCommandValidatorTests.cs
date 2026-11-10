using System.Text;
using Eleven.Application.Instructors.Commands;
using Eleven.Application.Instructors.DTOs;
using FluentAssertions;

namespace Eleven.Application.Tests.Instructors;

public class InstructorCommandValidatorTests
{
    [Fact]
    public void CreateInstructorValidator_WithoutArabicTranslation_ShouldFail()
    {
        var validator = new CreateInstructorCommandValidator();
        var command = new CreateInstructorCommand(
            null,
            1,
            true,
            [new InstructorTranslationDto("en", "John Doe", "Bio", "Specialty")]);

        var result = validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Fact]
    public void CreateInstructorValidator_WithValidArabicTranslation_ShouldPass()
    {
        var validator = new CreateInstructorCommandValidator();
        var command = new CreateInstructorCommand(
            null,
            1,
            true,
            [
                new InstructorTranslationDto("ar", "أحمد علي", "سيرة ذاتية", "تخصص رياضيات"),
                new InstructorTranslationDto("en", "Ahmed Ali", "Bio", "Math")
            ]);

        var result = validator.Validate(command);
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void CreateInstructorValidator_WithNegativeDisplayOrder_ShouldFail()
    {
        var validator = new CreateInstructorCommandValidator();
        var command = new CreateInstructorCommand(
            null,
            -5,
            true,
            [new InstructorTranslationDto("ar", "أحمد علي", "سيرة", "تخصص")]);

        var result = validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "DisplayOrder");
    }

    [Fact]
    public void UpdateInstructorValidator_WithEmptyId_ShouldFail()
    {
        var validator = new UpdateInstructorCommandValidator();
        var command = new UpdateInstructorCommand(
            Guid.Empty,
            null,
            1,
            true,
            [new InstructorTranslationDto("ar", "أحمد علي", "سيرة", "تخصص")]);

        var result = validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Id");
    }

    [Fact]
    public void ReorderInstructorsValidator_WithEmptyIds_ShouldFail()
    {
        var validator = new ReorderInstructorsCommandValidator();
        var command = new ReorderInstructorsCommand([]);

        var result = validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Ids");
    }

    [Fact]
    public void UploadPhotoValidator_WithSvgExtension_ShouldFail()
    {
        var validator = new UploadInstructorPhotoCommandValidator();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<svg></svg>"));
        var command = new UploadInstructorPhotoCommand(
            Guid.NewGuid(),
            stream,
            "photo.svg",
            "image/svg+xml");

        var result = validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "FileName");
    }

    [Fact]
    public void UploadPhotoValidator_WithValidJpg_ShouldPass()
    {
        var validator = new UploadInstructorPhotoCommandValidator();
        using var stream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10]);
        var command = new UploadInstructorPhotoCommand(
            Guid.NewGuid(),
            stream,
            "avatar.jpg",
            "image/jpeg");

        var result = validator.Validate(command);
        result.IsValid.Should().BeTrue();
    }
}
