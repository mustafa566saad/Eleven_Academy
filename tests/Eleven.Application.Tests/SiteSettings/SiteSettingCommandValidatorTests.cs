using Eleven.Application.SiteSettings.Commands;
using Eleven.Application.SiteSettings.DTOs;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.SiteSettings;

public class SiteSettingCommandValidatorTests
{
    private readonly CreateSiteSettingCommandValidator _createValidator = new();
    private readonly UpdateSiteSettingCommandValidator _updateValidator = new();

    [Fact]
    public async Task CreateValidator_WithBilingualTranslations_ShouldBeValid()
    {
        var command = new CreateSiteSettingCommand(
            "academy.name",
            "Text",
            null,
            true,
            "Academy display name",
            new List<SiteSettingTranslationDto>
            {
                new("ar", "أكاديمية إليفن"),
                new("en", "Eleven Academy")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task CreateValidator_WithArabicOnly_ShouldBeValid()
    {
        var command = new CreateSiteSettingCommand(
            "academy.about",
            "Text",
            null,
            true,
            "About us text",
            new List<SiteSettingTranslationDto>
            {
                new("ar", "نبذة عن الأكاديمية")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateValidator_WithEmptyKey_ShouldFail(string key)
    {
        var command = new CreateSiteSettingCommand(
            key,
            "Text",
            null,
            true,
            "Description",
            new List<SiteSettingTranslationDto>
            {
                new("ar", "القيمة بالعربية")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Key");
    }

    [Fact]
    public async Task CreateValidator_WithKeyExceeding100Chars_ShouldFail()
    {
        var longKey = new string('k', 101);
        var command = new CreateSiteSettingCommand(
            longKey,
            "Text",
            null,
            true,
            "Description",
            new List<SiteSettingTranslationDto>
            {
                new("ar", "القيمة بالعربية")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Key");
    }

    [Fact]
    public async Task CreateValidator_WithNoTranslations_ShouldFail()
    {
        var command = new CreateSiteSettingCommand(
            "academy.name",
            "Text",
            null,
            true,
            "Description",
            new List<SiteSettingTranslationDto>());

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Fact]
    public async Task CreateValidator_WithoutArabicTranslation_ShouldFail()
    {
        var command = new CreateSiteSettingCommand(
            "academy.name",
            "Text",
            null,
            true,
            "Description",
            new List<SiteSettingTranslationDto>
            {
                new("en", "Only English translation")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Fact]
    public async Task CreateValidator_WithWhitespaceArabicTranslation_ShouldFail()
    {
        var command = new CreateSiteSettingCommand(
            "academy.name",
            "Text",
            null,
            true,
            "Description",
            new List<SiteSettingTranslationDto>
            {
                new("ar", "   "),
                new("en", "English text")
            });

        var result = await _createValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }

    [Fact]
    public async Task UpdateValidator_WithValidArabicTranslation_ShouldBeValid()
    {
        var command = new UpdateSiteSettingCommand(
            "academy.name",
            "Text",
            null,
            true,
            "Updated description",
            new List<SiteSettingTranslationDto>
            {
                new("ar", "أكاديمية إليفن المحدثة"),
                new("en", "Eleven Academy Updated")
            });

        var result = await _updateValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateValidator_WithoutArabicTranslation_ShouldFail()
    {
        var command = new UpdateSiteSettingCommand(
            "academy.name",
            "Text",
            null,
            true,
            "Updated description",
            new List<SiteSettingTranslationDto>
            {
                new("en", "Eleven Academy Updated")
            });

        var result = await _updateValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Translations");
    }
}

