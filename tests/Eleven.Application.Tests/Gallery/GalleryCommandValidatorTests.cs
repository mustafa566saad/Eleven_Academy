using System.Text;
using Eleven.Application.Gallery.Commands;
using FluentAssertions;
using Xunit;

namespace Eleven.Application.Tests.Gallery;

public class GalleryCommandValidatorTests
{
    private readonly UploadGalleryImageCommandValidator _uploadValidator = new();
    private readonly ReorderGalleryCommandValidator _reorderValidator = new();

    [Theory]
    [InlineData("banner.jpg", "image/jpeg")]
    [InlineData("banner.jpeg", "image/jpeg")]
    [InlineData("image.png", "image/png")]
    [InlineData("picture.gif", "image/gif")]
    [InlineData("graphic.webp", "image/webp")]

    public async Task UploadValidator_WithValidImageExtensionsAndMimeTypes_ShouldBeValid(string fileName, string contentType)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake image data"));
        var command = new UploadGalleryImageCommand(stream, fileName, contentType);

        var result = await _uploadValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("icon.svg", "image/svg+xml")]
    [InlineData("document.pdf", "application/pdf")]
    [InlineData("text.txt", "text/plain")]
    [InlineData("script.sh", "application/x-sh")]
    [InlineData("archive.zip", "application/zip")]
    [InlineData("app.exe", "application/octet-stream")]
    public async Task UploadValidator_WithDisallowedExtensionOrMime_ShouldFail(string fileName, string contentType)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake non-image data"));
        var command = new UploadGalleryImageCommand(stream, fileName, contentType);

        var result = await _uploadValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task UploadValidator_WithImageExtensionButWrongMimeType_ShouldFail()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake image data"));
        var command = new UploadGalleryImageCommand(stream, "photo.jpg", "application/octet-stream");

        var result = await _uploadValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "ContentType");
    }

    [Fact]
    public async Task UploadValidator_WithImageMimeTypeButWrongExtension_ShouldFail()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake image data"));
        var command = new UploadGalleryImageCommand(stream, "document.pdf", "image/jpeg");

        var result = await _uploadValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "FileName");
    }

    [Fact]
    public async Task UploadValidator_WithEmptyStream_ShouldFail()
    {
        using var stream = new MemoryStream([]);
        var command = new UploadGalleryImageCommand(stream, "photo.png", "image/png");

        var result = await _uploadValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "ContentStream");
    }

    [Fact]
    public async Task ReorderValidator_WithUniqueGuids_ShouldBeValid()
    {
        var ids = new List<Guid> { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var command = new ReorderGalleryCommand(ids);

        var result = await _reorderValidator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task ReorderValidator_WithEmptyList_ShouldFail()
    {
        var command = new ReorderGalleryCommand([]);

        var result = await _reorderValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "OrderedIds");
    }

    [Fact]
    public async Task ReorderValidator_WithDuplicates_ShouldFail()
    {
        var duplicateId = Guid.NewGuid();
        var command = new ReorderGalleryCommand([duplicateId, duplicateId]);

        var result = await _reorderValidator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "OrderedIds");
    }
}
