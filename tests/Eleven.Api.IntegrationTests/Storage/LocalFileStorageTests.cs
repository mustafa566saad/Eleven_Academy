using System.Text;
using Eleven.Infrastructure.Storage;
using FluentAssertions;
using Xunit;

namespace Eleven.Api.IntegrationTests.Storage;

public class LocalFileStorageTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly LocalFileStorage _storage;
    private readonly FileStorageOptions _options;

    public LocalFileStorageTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"ElevenStorageTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);

        _options = new FileStorageOptions
        {
            RootPath = _tempDirectory,
            MaxFileSizeBytes = 1024 * 1024, // 1 MB
            AllowedExtensions = [".jpg", ".png", ".webp", ".pdf", ".txt"]
        };

        _storage = new LocalFileStorage(_options);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            try
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
            catch
            {
                // Ignore cleanup errors in temp
            }
        }
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task SaveReadExistsDelete_CompleteLifecycle_Succeeds()
    {
        // 1. Save
        const string content = "Eleven Academy Course Material Content";
        var contentBytes = Encoding.UTF8.GetBytes(content);
        using var stream = new MemoryStream(contentBytes);

        var key = await _storage.SaveAsync(stream, "notes.pdf", "application/pdf", "materials");

        // Verify key format: {folder}/{guid}{ext}
        key.Should().StartWith("materials/");
        key.Should().EndWith(".pdf");
        var parts = key.Split('/');
        parts.Length.Should().Be(2);
        parts[0].Should().Be("materials");
        parts[1].Length.Should().Be(32 + ".pdf".Length); // 32-char hex guid + .pdf

        // 2. Exists
        var exists = await _storage.ExistsAsync(key);
        exists.Should().BeTrue();

        // 3. Read
        await using (var readStream = await _storage.OpenReadAsync(key))
        using (var reader = new StreamReader(readStream, Encoding.UTF8))
        {
            var readContent = await reader.ReadToEndAsync();
            readContent.Should().Be(content);
        }

        // 4. Delete
        var deleted = await _storage.DeleteAsync(key);
        deleted.Should().BeTrue();

        // 5. Exists after delete
        var existsAfter = await _storage.ExistsAsync(key);
        existsAfter.Should().BeFalse();
    }

    [Fact]
    public async Task MissingFileBehavior_ReturnsExpectedResults()
    {
        const string missingKey = "materials/nonexistent_file_key.pdf";

        // ExistsAsync returns false
        var exists = await _storage.ExistsAsync(missingKey);
        exists.Should().BeFalse();

        // OpenReadAsync throws FileNotFoundException
        var openAct = async () => await _storage.OpenReadAsync(missingKey);
        await openAct.Should().ThrowAsync<FileNotFoundException>();

        // DeleteAsync returns false
        var deleted = await _storage.DeleteAsync(missingKey);
        deleted.Should().BeFalse();
    }

    [Theory]
    [InlineData("../secrets")]
    [InlineData("materials/../../etc")]
    [InlineData("..")]
    [InlineData(@"sub\folder")]
    [InlineData("/absolute/path")]
    [InlineData("C:/Windows")]
    public async Task SaveAsync_PathTraversalInFolder_ThrowsArgumentException(string maliciousFolder)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("test"));

        var act = async () => await _storage.SaveAsync(stream, "avatar.png", "image/png", maliciousFolder);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("materials/../../passwords.txt")]
    [InlineData(@"materials\image.png")]
    [InlineData("/etc/passwd")]
    [InlineData("C:/Windows/system.ini")]
    public async Task StorageOperations_PathTraversalInKey_ThrowsArgumentException(string maliciousKey)
    {
        var openAct = async () => await _storage.OpenReadAsync(maliciousKey);
        await openAct.Should().ThrowAsync<ArgumentException>();

        var existsAct = async () => await _storage.ExistsAsync(maliciousKey);
        await existsAct.Should().ThrowAsync<ArgumentException>();

        var deleteAct = async () => await _storage.DeleteAsync(maliciousKey);
        await deleteAct.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData("malicious.exe")]
    [InlineData("script.sh")]
    [InlineData("payload.bat")]
    [InlineData("shell.php")]
    [InlineData("noextension")]
    public async Task SaveAsync_DisallowedExtension_ThrowsInvalidOperationException(string disallowedFileName)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("code"));

        var act = async () => await _storage.SaveAsync(stream, disallowedFileName, "application/octet-stream", "uploads");

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*not allowed*");
    }

    [Fact]
    public async Task SaveAsync_OversizeStream_ThrowsInvalidOperationException_AndLeavesNoFile()
    {
        // Storage configured with 1024 bytes limit
        var smallOptions = new FileStorageOptions
        {
            RootPath = _tempDirectory,
            MaxFileSizeBytes = 1024,
            AllowedExtensions = [".png"]
        };
        var storage = new LocalFileStorage(smallOptions);

        // 2048 bytes of content (exceeds 1024 limit)
        var oversizedBytes = new byte[2048];
        new Random(42).NextBytes(oversizedBytes);
        using var stream = new MemoryStream(oversizedBytes);

        var act = async () => await storage.SaveAsync(stream, "image.png", "image/png", "photos");

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*exceeds*");

        // Verify no leftover file was created in the photos folder
        var photosDir = Path.Combine(_tempDirectory, "photos");
        if (Directory.Exists(photosDir))
        {
            Directory.GetFiles(photosDir).Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("image.jpg", new byte[] { 0x50, 0x4B, 0x03, 0x04 })] // ZIP bytes in .jpg
    [InlineData("image.png", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 })] // JPEG bytes in .png
    [InlineData("image.webp", new byte[] { 0x89, 0x50, 0x4E, 0x47 })] // PNG bytes in .webp
    [InlineData("image.jpg", new byte[] { 0x41, 0x42, 0x43, 0x44 })] // Plain ASCII in .jpg
    public async Task SaveAsync_ExtensionContentMismatch_ThrowsInvalidOperationException(string fileName, byte[] content)
    {
        using var stream = new MemoryStream(content);

        var act = async () => await _storage.SaveAsync(stream, fileName, "image/jpeg", "photos");

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*does not match*");
    }

    [Fact]
    public async Task SaveAsync_ValidJpegMagicBytes_Succeeds()
    {
        var validJpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };
        using var stream = new MemoryStream(validJpeg);

        var key = await _storage.SaveAsync(stream, "photo.jpg", "image/jpeg", "photos");

        key.Should().StartWith("photos/");
        (await _storage.ExistsAsync(key)).Should().BeTrue();
    }
}

