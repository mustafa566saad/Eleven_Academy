using Eleven.Application.Testimonials.Commands;
using Eleven.Application.Testimonials.DTOs;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Testimonials;

public class TestimonialCommandValidatorTests
{
    private readonly CreateTestimonialCommandValidator _createValidator = new();
    private readonly UpdateTestimonialCommandValidator _updateValidator = new();

    [Fact]
    public async Task CreateValidator_WithBilingualTranslations_ShouldBeValid()
    {
        var command = new CreateTestimonialCommand(
            "أحمد علي",
            "public/gallery/student1.jpg",
            1,
            true,
            new List<TestimonialTranslationDto>
            {
                new("ar", "تجربة تعليمية ممتازة جداً", "مهندس برمجيات"),
                new("en", "Great learning experience", "Software Engineer")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task CreateValidator_WithArabicOnly_ShouldBeValid()
    {
        var command = new CreateTestimonialCommand(
            "سارة محمد",
            null,
            null,
            true,
            new List<TestimonialTranslationDto>
            {
                new("ar", "الدورة غيرت مساري المهني", "طالبة خريجة")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateValidator_WithEmptyAuthorName_ShouldFail(string authorName)
    {
        var command = new CreateTestimonialCommand(
            authorName,
            null,
            1,
            true,
            new List<TestimonialTranslationDto>
            {
                new("ar", "محتوى رائع", null)
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "AuthorName");
    }

    [Fact]
    public async Task CreateValidator_WithAuthorNameExceeding200Chars_ShouldFail()
    {
        var longName = new string('a', 201);
        var command = new CreateTestimonialCommand(
            longName,
            null,
            1,
            true,
            new List<TestimonialTranslationDto>
            {
                new("ar", "محتوى رائع", null)
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "AuthorName");
    }

    [Fact]
    public async Task CreateValidator_WithPhotoStorageKeyExceeding500Chars_ShouldFail()
    {
        var longKey = new string('k', 501);
        var command = new CreateTestimonialCommand(
            "أحمد",
            longKey,
            1,
            true,
            new List<TestimonialTranslationDto>
            {
                new("ar", "محتوى رائع", null)
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "PhotoStorageKey");
    }

    [Fact]
    public async Task CreateValidator_WithEmptyTranslations_ShouldFail()
    {
        var command = new CreateTestimonialCommand(
            "أحمد",
            null,
            1,
            true,
            []);

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Fact]
    public async Task CreateValidator_WithoutArabicTranslation_ShouldFail()
    {
        var command = new CreateTestimonialCommand(
            "John Doe",
            null,
            1,
            true,
            new List<TestimonialTranslationDto>
            {
                new("en", "Only English provided", "Developer")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateValidator_WithEmptyArabicContent_ShouldFail(string arabicContent)
    {
        var command = new CreateTestimonialCommand(
            "أحمد",
            null,
            1,
            true,
            new List<TestimonialTranslationDto>
            {
                new("ar", arabicContent, "مهندس"),
                new("en", "Valid English", "Engineer")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Fact]
    public async Task UpdateValidator_WithValidData_ShouldBeValid()
    {
        var command = new UpdateTestimonialCommand(
            Guid.NewGuid(),
            "محمود حسن",
            "public/gallery/updated.png",
            2,
            true,
            new List<TestimonialTranslationDto>
            {
                new("ar", "محتوى محدث", "مدير تقني"),
                new("en", "Updated content", "Tech Lead")
            });

        var result = await _updateValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateValidator_WithEmptyId_ShouldFail()
    {
        var command = new UpdateTestimonialCommand(
            Guid.Empty,
            "محمود حسن",
            null,
            1,
            true,
            new List<TestimonialTranslationDto>
            {
                new("ar", "محتوى محدث", null)
            });

        var result = await _updateValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Id");
    }

    [Fact]
    public async Task UpdateValidator_WithoutArabicTranslation_ShouldFail()
    {
        var command = new UpdateTestimonialCommand(
            Guid.NewGuid(),
            "محمود حسن",
            null,
            1,
            true,
            new List<TestimonialTranslationDto>
            {
                new("en", "English only", null)
            });

        var result = await _updateValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }
}
