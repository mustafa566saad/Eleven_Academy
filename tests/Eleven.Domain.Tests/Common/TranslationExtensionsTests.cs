using Eleven.Domain.Common;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Common;

public class TranslationExtensionsTests
{
    private sealed record TestItemTranslation(string LanguageCode, string Title) : ITranslation;

    [Fact]
    public void GetTranslation_WhenRequestedLanguageAvailable_ReturnsRequestedTranslation()
    {
        // Arrange
        var translations = new List<TestItemTranslation>
        {
            new("ar", "العنوان بالعربية"),
            new("en", "Title in English")
        };

        // Act
        var result = translations.GetTranslation("en");

        // Assert
        result.Should().NotBeNull();
        result!.Title.Should().Be("Title in English");
        result.LanguageCode.Should().Be("en");
    }

    [Fact]
    public void GetTranslation_IsCaseInsensitive_ReturnsMatchingTranslation()
    {
        // Arrange
        var translations = new List<TestItemTranslation>
        {
            new("ar", "العنوان بالعربية"),
            new("en", "Title in English")
        };

        // Act
        var result = translations.GetTranslation("EN");

        // Assert
        result.Should().NotBeNull();
        result!.LanguageCode.Should().Be("en");
    }

    [Fact]
    public void GetTranslation_WhenRequestedLanguageNotFound_FallsBackToArabic()
    {
        // Arrange
        var translations = new List<TestItemTranslation>
        {
            new("ar", "العنوان الافتراضي بالعربية"),
            new("en", "English Title")
        };

        // Act (French requested, not present)
        var result = translations.GetTranslation("fr");

        // Assert
        result.Should().NotBeNull();
        result!.LanguageCode.Should().Be("ar");
        result.Title.Should().Be("العنوان الافتراضي بالعربية");
    }

    [Fact]
    public void GetTranslation_WhenRequestedAndArabicUnavailable_FallsBackToFirstAvailable()
    {
        // Arrange
        var translations = new List<TestItemTranslation>
        {
            new("de", "Titel auf Deutsch"),
            new("es", "Título en Español")
        };

        // Act (French requested, neither fr nor ar exists)
        var result = translations.GetTranslation("fr");

        // Assert
        result.Should().NotBeNull();
        result!.LanguageCode.Should().Be("de");
        result.Title.Should().Be("Titel auf Deutsch");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GetTranslation_WhenRequestedLanguageNullOrWhitespace_FallsBackToArabic(string? requestedLang)
    {
        // Arrange
        var translations = new List<TestItemTranslation>
        {
            new("en", "English Title"),
            new("ar", "العنوان بالعربية")
        };

        // Act
        var result = translations.GetTranslation(requestedLang);

        // Assert
        result.Should().NotBeNull();
        result!.LanguageCode.Should().Be("ar");
    }

    [Fact]
    public void GetTranslation_WhenRequestedNullAndNoArabic_FallsBackToFirstAvailable()
    {
        // Arrange
        var translations = new List<TestItemTranslation>
        {
            new("en", "English Title")
        };

        // Act
        var result = translations.GetTranslation(null);

        // Assert
        result.Should().NotBeNull();
        result!.LanguageCode.Should().Be("en");
    }

    [Fact]
    public void GetTranslation_WhenCollectionIsNull_ReturnsNull()
    {
        // Arrange
        IEnumerable<TestItemTranslation>? translations = null;

        // Act
        var result = translations.GetTranslation("ar");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public void GetTranslation_WhenCollectionIsEmpty_ReturnsNull()
    {
        // Arrange
        var translations = new List<TestItemTranslation>();

        // Act
        var result = translations.GetTranslation("en");

        // Assert
        result.Should().BeNull();
    }
}
