using System.IO.Compression;
using System.Text;
using Eleven.Api.Filters;
using Eleven.Application.Common.Interfaces;
using Eleven.Application.Common.Options;
using Eleven.Application.Common.Uploads;
using Eleven.Infrastructure.Catalog.Materials;
using Eleven.Infrastructure.Storage;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Eleven.Api.IntegrationTests.Storage;

[Collection("IntegrationTests")]
public class UploadServiceAndPolicyTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>, IDisposable
{
    private readonly CustomWebApplicationFactory _factory = factory;
    private readonly string _tempRoot = CreateTempDir();

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"ElevenUploadTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            try
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
            catch
            {
                // Ignore temp cleanup errors
            }
        }

        GC.SuppressFinalize(this);
    }

    private (UploadService Service, LocalFileStorage Storage, string Root) CreateIsolatedService(
        Action<UploadPolicyOptions>? configurePolicy = null)
    {
        var subRoot = Path.Combine(_tempRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(subRoot);

        var fileStorageOptions = new FileStorageOptions
        {
            RootPath = subRoot,
            MaxFileSizeBytes = 50L * 1024 * 1024,
            AllowedExtensions =
            [
                ".jpg", ".jpeg", ".png", ".gif", ".webp",
                ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
                ".txt", ".zip", ".mp4"
            ]
        };

        var storage = new LocalFileStorage(fileStorageOptions);
        var policyOptions = new UploadPolicyOptions();
        configurePolicy?.Invoke(policyOptions);

        var service = new UploadService(
            storage,
            Options.Create(policyOptions),
            NullLogger<UploadService>.Instance);

        return (service, storage, subRoot);
    }

    private static byte[] CreateValidZipBytes(bool includeContentTypesXml)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entryName = includeContentTypesXml ? "[Content_Types].xml" : "readme.txt";
            var entry = archive.CreateEntry(entryName);
            using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
            writer.Write(includeContentTypesXml
                ? "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types></Types>"
                : "plain zip content");
        }

        return ms.ToArray();
    }

    private static byte[] GetValidSampleBytes(string extension) => extension switch
    {
        ".pdf" => "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF"u8.ToArray(),
        ".png" => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D],
        ".jpg" => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01],
        ".webp" => [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50],
        ".zip" => CreateValidZipBytes(includeContentTypesXml: false),
        ".docx" or ".pptx" or ".xlsx" => CreateValidZipBytes(includeContentTypesXml: true),
        ".txt" => "Hello Eleven Academy\nLine 2\n"u8.ToArray(),
        ".mp4" => [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x70, 0x34, 0x32],
        _ => throw new ArgumentOutOfRangeException(nameof(extension), extension, null)
    };

    [Theory]
    [InlineData(".pdf", "application/pdf")]
    [InlineData(".docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData(".pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation")]
    [InlineData(".xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [InlineData(".txt", "text/plain")]
    [InlineData(".zip", "application/zip")]
    [InlineData(".png", "image/png")]
    [InlineData(".jpg", "image/jpeg")]
    [InlineData(".webp", "image/webp")]
    [InlineData(".mp4", "video/mp4")]
    public async Task SaveAsync_ValidSampleForAllowedType_SucceedsAndStoresUnderPrivateFolder(
        string ext,
        string expectedMimeType)
    {
        var (service, storage, _) = CreateIsolatedService();
        var bytes = GetValidSampleBytes(ext);
        using var stream = new MemoryStream(bytes);

        var result = await service.SaveAsync(
            UploadCategory.Materials,
            "private/materials/cohort-1",
            stream,
            $"lecture_notes{ext}");

        result.IsSuccess.Should().BeTrue();
        result.Value.Key.Should().StartWith("private/materials/cohort-1/");
        result.Value.Key.Should().EndWith(ext);
        result.Value.Key.Should().NotContain("lecture_notes");
        result.Value.OriginalFileName.Should().Be($"lecture_notes{ext}");
        result.Value.SizeBytes.Should().Be(bytes.Length);
        result.Value.ContentType.Should().Be(expectedMimeType);
        (await storage.ExistsAsync(result.Value.Key)).Should().BeTrue();
    }

    [Theory]
    [InlineData("page.html")]
    [InlineData("vector.svg")]
    [InlineData("malware.exe")]
    [InlineData("script.js")]
    [InlineData("shell.php")]
    [InlineData("run.bat")]
    public async Task SaveAsync_DisallowedExtension_ReturnsValidationErrorAndStoresNothing(string fileName)
    {
        var (service, _, root) = CreateIsolatedService();
        using var stream = new MemoryStream("harmless"u8.ToArray());

        var result = await service.SaveAsync(
            UploadCategory.Materials,
            "private/materials/cohort-1",
            stream,
            fileName);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Upload.ExtensionNotAllowed");
        Directory.GetFiles(root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_HtmlRenamedToPdf_ReturnsContentMismatchAndStoresNothing()
    {
        var (service, _, root) = CreateIsolatedService();
        using var stream = new MemoryStream("<html><body><script>alert(1)</script></body></html>"u8.ToArray());

        var result = await service.SaveAsync(
            UploadCategory.AssignmentAttachments,
            "private/assignments/a1",
            stream,
            "fake.pdf");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Upload.ContentMismatch");
        Directory.GetFiles(root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_ZipWithoutContentTypesRenamedToDocx_ReturnsContentMismatchAndStoresNothing()
    {
        var (service, _, root) = CreateIsolatedService();
        var plainZip = CreateValidZipBytes(includeContentTypesXml: false);
        using var stream = new MemoryStream(plainZip);

        var result = await service.SaveAsync(
            UploadCategory.AssignmentAttachments,
            "private/assignments/a1",
            stream,
            "missing-ct.docx");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Upload.ContentMismatch");
        Directory.GetFiles(root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_ExeRenamedToZip_ReturnsContentMismatchAndStoresNothing()
    {
        var (service, _, root) = CreateIsolatedService();
        var exeBytes = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00 }; // MZ header
        using var stream = new MemoryStream(exeBytes);

        var result = await service.SaveAsync(
            UploadCategory.SubmissionAttachments,
            "private/submissions/s1",
            stream,
            "payload.zip");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Upload.ContentMismatch");
        Directory.GetFiles(root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_TxtWithNulByteInFirst8Kb_ReturnsContentMismatchAndStoresNothing()
    {
        var (service, _, root) = CreateIsolatedService();
        var bytes = "hello\0world"u8.ToArray();
        using var stream = new MemoryStream(bytes);

        var result = await service.SaveAsync(
            UploadCategory.SubmissionAttachments,
            "private/submissions/s1",
            stream,
            "notes.txt");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Upload.ContentMismatch");
        Directory.GetFiles(root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_OversizeFile_ReturnsFileTooLargeAndStoresNothing()
    {
        var (service, _, root) = CreateIsolatedService(opts =>
        {
            opts.SubmissionAttachments.MaxBytes = 512;
        });

        var payload = new byte[1024];
        "%PDF-"u8.CopyTo(payload);
        using var stream = new MemoryStream(payload);

        var result = await service.SaveAsync(
            UploadCategory.SubmissionAttachments,
            "private/submissions/s1",
            stream,
            "big.pdf");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Upload.FileTooLarge");
        Directory.GetFiles(root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_PublicFolder_ReturnsInvalidFolderAndStoresNothing()
    {
        var (service, _, root) = CreateIsolatedService();
        using var stream = new MemoryStream(GetValidSampleBytes(".pdf"));

        var result = await service.SaveAsync(
            UploadCategory.Materials,
            "public/materials",
            stream,
            "notes.pdf");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Upload.InvalidFolder");
        Directory.GetFiles(root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_OriginalFileNameSanitization_RemovesUnsafeCharsAndCapsAt200()
    {
        var (service, _, _) = CreateIsolatedService();
        using var stream = new MemoryStream(GetValidSampleBytes(".pdf"));

        var dirtyName = "../../path/to/\"my'\r\nfile_" + new string('a', 220) + ".pdf";
        var result = await service.SaveAsync(
            UploadCategory.Materials,
            "private/materials/cohort-1",
            stream,
            dirtyName);

        result.IsSuccess.Should().BeTrue();
        var savedName = result.Value.OriginalFileName;
        savedName.Length.Should().Be(200);
        savedName.Should().EndWith(".pdf");
        savedName.Should().NotContainAny("/", "\\", "\"", "'", "\r", "\n");
    }

    [Fact]
    public void UploadRequestLimitAttribute_SetsMaxRequestBodySizeAndFormFeatureBeforeBodyRead()
    {
        var policyOptions = new UploadPolicyOptions();
        var services = new ServiceCollection()
            .AddSingleton(Options.Create(policyOptions))
            .BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = services };
        var fakeBodySizeFeature = new FakeHttpMaxRequestBodySizeFeature();
        httpContext.Features.Set<IHttpMaxRequestBodySizeFeature>(fakeBodySizeFeature);

        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var resourceExecutingContext = new ResourceExecutingContext(
            actionContext,
            Array.Empty<IFilterMetadata>(),
            Array.Empty<IValueProviderFactory>());

        var filter = new UploadRequestLimitAttribute(UploadCategory.AssignmentAttachments);
        filter.OnResourceExecuting(resourceExecutingContext);

        var expectedMax = policyOptions.AssignmentAttachments.MaxBytes
            * policyOptions.AssignmentAttachments.MaxFiles
            + UploadRequestLimitAttribute.OverheadBytes;

        fakeBodySizeFeature.MaxRequestBodySize.Should().Be(expectedMax);
        httpContext.Features.Get<IFormFeature>().Should().BeOfType<FormFeature>();
    }

    [Fact]
    public void StartupValidation_AppsettingsBoundCorrectly_AndForbiddenExtensionFailsHostStartup()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var opts = scope.ServiceProvider.GetRequiredService<IOptions<UploadPolicyOptions>>().Value;
            opts.Materials.MaxBytes.Should().Be(52_428_800);
            opts.Materials.MaxFiles.Should().Be(1);
            opts.AssignmentAttachments.MaxBytes.Should().Be(26_214_400);
            opts.AssignmentAttachments.MaxFiles.Should().Be(10);
            opts.SubmissionAttachments.MaxBytes.Should().Be(10_485_760);
            opts.SubmissionAttachments.MaxFiles.Should().Be(5);
            scope.ServiceProvider.GetRequiredService<IUploadService>().Should().BeOfType<UploadService>();
        }

        using var invalidFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Uploads:Materials:AllowedExtensions:0"] = ".exe"
                });
            });
        });

        var act = () => invalidFactory.CreateClient();
        act.Should().Throw<OptionsValidationException>()
            .Where(ex => ex.Message.Contains(".exe", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class FakeHttpMaxRequestBodySizeFeature : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly => false;
        public long? MaxRequestBodySize { get; set; }
    }
}
