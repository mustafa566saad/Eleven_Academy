using Eleven.Application.Faq.Commands;
using Eleven.Application.Faq.DTOs;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Faq;

public class FaqCommandValidatorTests
{
    private readonly CreateFaqItemCommandValidator _createValidator = new();
    private readonly UpdateFaqItemCommandValidator _updateValidator = new();

    [Fact]
    public async Task CreateValidator_WithBilingualTranslations_ShouldBeValid()
    {
        var command = new CreateFaqItemCommand(
            1,
            true,
            new List<FaqItemTranslationDto>
            {
                new("ar", "ما هي شروط الالتحاق بالأكاديمية؟", "اجتياز اختبار القبول والمقابلة الشخصية."),
                new("en", "What are the admission requirements?", "Passing the entrance exam and personal interview.")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task CreateValidator_WithArabicOnly_ShouldBeValid()
    {
        var command = new CreateFaqItemCommand(
            null,
            true,
            new List<FaqItemTranslationDto>
            {
                new("ar", "هل تقدمون شهادات معتمدة؟", "نعم، جميع الشهادات معتمدة محلياً ودولياً.")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task CreateValidator_WithEmptyTranslations_ShouldFail()
    {
        var command = new CreateFaqItemCommand(1, true, []);

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Fact]
    public async Task CreateValidator_WithoutArabicTranslation_ShouldFail()
    {
        var command = new CreateFaqItemCommand(
            1,
            true,
            new List<FaqItemTranslationDto>
            {
                new("en", "Is financial aid available?", "Yes, based on need.")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateValidator_WithEmptyArabicQuestion_ShouldFail(string question)
    {
        var command = new CreateFaqItemCommand(
            1,
            true,
            new List<FaqItemTranslationDto>
            {
                new("ar", question, "إجابة صالحة"),
                new("en", "Valid question?", "Valid answer.")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateValidator_WithEmptyArabicAnswer_ShouldFail(string answer)
    {
        var command = new CreateFaqItemCommand(
            1,
            true,
            new List<FaqItemTranslationDto>
            {
                new("ar", "سؤال صالح؟", answer),
                new("en", "Valid question?", "Valid answer.")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Fact]
    public async Task CreateValidator_WithQuestionExceeding1000Chars_ShouldFail()
    {
        var longQuestion = new string('q', 1001);
        var command = new CreateFaqItemCommand(
            1,
            true,
            new List<FaqItemTranslationDto>
            {
                new("ar", longQuestion, "إجابة صالحة")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName.Contains("Question"));
    }

    [Fact]
    public async Task CreateValidator_WithAnswerExceeding4000Chars_ShouldFail()
    {
        var longAnswer = new string('a', 4001);
        var command = new CreateFaqItemCommand(
            1,
            true,
            new List<FaqItemTranslationDto>
            {
                new("ar", "سؤال صالح؟", longAnswer)
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName.Contains("Answer"));
    }

    [Fact]
    public async Task UpdateValidator_WithValidData_ShouldBeValid()
    {
        var command = new UpdateFaqItemCommand(
            Guid.NewGuid(),
            2,
            true,
            new List<FaqItemTranslationDto>
            {
                new("ar", "سؤال محدث؟", "إجابة محدثة."),
                new("en", "Updated question?", "Updated answer.")
            });

        var result = await _updateValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateValidator_WithEmptyId_ShouldFail()
    {
        var command = new UpdateFaqItemCommand(
            Guid.Empty,
            1,
            true,
            new List<FaqItemTranslationDto>
            {
                new("ar", "سؤال محدث؟", "إجابة محدثة.")
            });

        var result = await _updateValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Id");
    }

    [Fact]
    public async Task UpdateValidator_WithoutArabicTranslation_ShouldFail()
    {
        var command = new UpdateFaqItemCommand(
            Guid.NewGuid(),
            1,
            true,
            new List<FaqItemTranslationDto>
            {
                new("en", "English question only", "English answer only")
            });

        var result = await _updateValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }
}
