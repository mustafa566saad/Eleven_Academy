namespace Eleven.Infrastructure.Storage;

public static class FileSignatureValidator
{
    private static readonly byte[] JpegHeader = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Gif87aHeader = [0x47, 0x49, 0x46, 0x38, 0x37, 0x61];
    private static readonly byte[] Gif89aHeader = [0x47, 0x49, 0x46, 0x38, 0x39, 0x61];
    private static readonly byte[] RiffHeader = [0x52, 0x49, 0x46, 0x46];
    private static readonly byte[] WebpHeader = [0x57, 0x45, 0x42, 0x50];

    public record SignatureValidationResult(bool IsValid, string? ErrorMessage)
    {
        public static SignatureValidationResult Success() => new(true, null);
        public static SignatureValidationResult Failure(string errorMessage) => new(false, errorMessage);
    }

    /// <summary>
    /// Validates leading magic bytes for image file types (jpg, jpeg, png, gif, webp).
    /// Returns a validation error result rather than throwing an exception.
    /// Non-image file extensions pass through without inspection.
    /// </summary>
    public static SignatureValidationResult Validate(Stream stream, string extension)
    {
        if (stream is null)
        {
            return SignatureValidationResult.Failure("Stream is required for signature validation.");
        }

        var ext = extension.Trim().ToLowerInvariant();
        if (!ext.StartsWith('.'))
        {
            ext = $".{ext}";
        }

        // Only validate recognized image extensions
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".gif" or ".webp"))
        {
            return SignatureValidationResult.Success();
        }

        long originalPosition = 0;
        if (stream.CanSeek)
        {
            originalPosition = stream.Position;
            stream.Position = 0;
        }

        try
        {
            Span<byte> header = stackalloc byte[16];
            var bytesRead = stream.Read(header);

            if (bytesRead < 4)
            {
                return SignatureValidationResult.Failure("File content is too small to be a valid image.");
            }

            var isValid = ext switch
            {
                ".jpg" or ".jpeg" => bytesRead >= 3 &&
                    header[0] == JpegHeader[0] &&
                    header[1] == JpegHeader[1] &&
                    header[2] == JpegHeader[2],

                ".png" => bytesRead >= 8 &&
                    header[..8].SequenceEqual(PngHeader),

                ".gif" => bytesRead >= 6 &&
                    (header[..6].SequenceEqual(Gif87aHeader) || header[..6].SequenceEqual(Gif89aHeader)),

                ".webp" => bytesRead >= 12 &&
                    header[..4].SequenceEqual(RiffHeader) &&
                    header.Slice(8, 4).SequenceEqual(WebpHeader),

                _ => true
            };

            return isValid
                ? SignatureValidationResult.Success()
                : SignatureValidationResult.Failure($"File content does not match the '{ext}' image extension.");
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }
}
