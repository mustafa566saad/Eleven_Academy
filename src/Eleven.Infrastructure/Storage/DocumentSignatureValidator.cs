using System.IO.Compression;

namespace Eleven.Infrastructure.Storage;

public static class DocumentSignatureValidator
{
    private static readonly byte[] PdfHeader = "%PDF-"u8.ToArray();
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpgHeader = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] RiffHeader = "RIFF"u8.ToArray();
    private static readonly byte[] WebpHeader = "WEBP"u8.ToArray();
    private static readonly byte[] ZipHeader = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] FtypBox = "ftyp"u8.ToArray();

    public sealed record ValidationResult(bool IsValid, string? ErrorMessage)
    {
        public static ValidationResult Success() => new(true, null);
        public static ValidationResult Failure(string errorMessage) => new(false, errorMessage);
    }

    public static ValidationResult Validate(Stream stream, string extension)
    {
        if (stream is null || !stream.CanRead)
        {
            return ValidationResult.Failure("Readable stream is required for signature validation.");
        }

        if (string.IsNullOrWhiteSpace(extension))
        {
            return ValidationResult.Failure("File extension is required for signature validation.");
        }

        var ext = extension.Trim().ToLowerInvariant();
        if (!ext.StartsWith('.'))
        {
            ext = $".{ext}";
        }

        if (stream.CanSeek)
        {
            stream.Position = 0;
        }

        try
        {
            return ext switch
            {
                ".pdf" => ValidatePrefix(stream, PdfHeader, ext),
                ".png" => ValidatePrefix(stream, PngHeader, ext),
                ".jpg" or ".jpeg" => ValidatePrefix(stream, JpgHeader, ext),
                ".webp" => ValidateWebp(stream),
                ".zip" => ValidatePrefix(stream, ZipHeader, ext),
                ".docx" or ".pptx" or ".xlsx" => ValidateOpenXml(stream, ext),
                ".txt" => ValidateText(stream),
                ".mp4" => ValidateMp4(stream),
                _ => ValidationResult.Failure($"No signature rule exists for extension '{ext}'.")
            };
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }
        }
    }

    private static ValidationResult ValidatePrefix(Stream stream, ReadOnlySpan<byte> expected, string ext)
    {
        Span<byte> buffer = stackalloc byte[16];
        var read = ReadExactOrUpTo(stream, buffer[..expected.Length]);
        if (read < expected.Length || !buffer[..expected.Length].SequenceEqual(expected))
        {
            return ValidationResult.Failure($"File content does not match the '{ext}' signature.");
        }

        return ValidationResult.Success();
    }

    private static ValidationResult ValidateWebp(Stream stream)
    {
        Span<byte> header = stackalloc byte[12];
        var read = ReadExactOrUpTo(stream, header);
        if (read < 12 || !header[..4].SequenceEqual(RiffHeader) || !header.Slice(8, 4).SequenceEqual(WebpHeader))
        {
            return ValidationResult.Failure("File content does not match the '.webp' signature.");
        }

        return ValidationResult.Success();
    }

    private static ValidationResult ValidateMp4(Stream stream)
    {
        Span<byte> header = stackalloc byte[8];
        var read = ReadExactOrUpTo(stream, header);
        if (read < 8 || !header.Slice(4, 4).SequenceEqual(FtypBox))
        {
            return ValidationResult.Failure("File content does not match the '.mp4' signature.");
        }

        return ValidationResult.Success();
    }

    private static ValidationResult ValidateText(Stream stream)
    {
        var buffer = new byte[8192];
        var totalRead = 0;

        while (totalRead < buffer.Length)
        {
            var bytesRead = stream.Read(buffer, totalRead, buffer.Length - totalRead);
            if (bytesRead == 0)
            {
                break;
            }

            if (buffer.AsSpan(totalRead, bytesRead).IndexOf((byte)0) >= 0)
            {
                return ValidationResult.Failure("Text file contains binary NUL bytes.");
            }

            totalRead += bytesRead;
        }

        return ValidationResult.Success();
    }

    private const int MaxOpenXmlEntries = 10_000;

    private static ValidationResult ValidateOpenXml(Stream stream, string ext)
    {
        Span<byte> header = stackalloc byte[4];
        var read = ReadExactOrUpTo(stream, header);
        if (read < 4 || !header.SequenceEqual(ZipHeader))
        {
            return ValidationResult.Failure($"File content does not match the '{ext}' archive signature.");
        }

        if (!stream.CanSeek)
        {
            return ValidationResult.Failure($"Stream must be seekable to validate '{ext}' archive structure.");
        }

        if (!TryReadZipEntryCount(stream, out var entryCount))
        {
            return ValidationResult.Failure($"File content is not a valid '{ext}' OpenXML archive.");
        }

        if (entryCount > MaxOpenXmlEntries)
        {
            return ValidationResult.Failure($"Archive '{ext}' exceeds the maximum allowed entry count ({MaxOpenXmlEntries}).");
        }

        stream.Position = 0;

        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var hasContentTypes = archive.Entries.Any(e =>
                string.Equals(e.FullName, "[Content_Types].xml", StringComparison.OrdinalIgnoreCase));

            return hasContentTypes
                ? ValidationResult.Success()
                : ValidationResult.Failure($"Archive '{ext}' is missing the required [Content_Types].xml entry.");
        }
        catch (InvalidDataException)
        {
            return ValidationResult.Failure($"File content is not a valid '{ext}' OpenXML archive.");
        }
    }

    private static bool TryReadZipEntryCount(Stream stream, out int entryCount)
    {
        entryCount = 0;
        const int minEocdSize = 22;
        if (stream.Length < minEocdSize)
        {
            return false;
        }

        var searchLen = (int)Math.Min(stream.Length, 65_535 + minEocdSize);
        stream.Position = stream.Length - searchLen;
        var tail = new byte[searchLen];
        var totalRead = 0;
        while (totalRead < searchLen)
        {
            var n = stream.Read(tail, totalRead, searchLen - totalRead);
            if (n == 0) break;
            totalRead += n;
        }

        for (var i = totalRead - minEocdSize; i >= 0; i--)
        {
            if (tail[i] == 0x50 && tail[i + 1] == 0x4B && tail[i + 2] == 0x05 && tail[i + 3] == 0x06)
            {
                var commentLen = tail[i + 20] | (tail[i + 21] << 8);
                if (i + minEocdSize + commentLen == totalRead)
                {
                    entryCount = tail[i + 10] | (tail[i + 11] << 8);
                    return entryCount != 0xFFFF;
                }
            }
        }

        return false;
    }

    private static int ReadExactOrUpTo(Stream stream, Span<byte> destination)
    {
        var totalRead = 0;
        while (totalRead < destination.Length)
        {
            var bytesRead = stream.Read(destination[totalRead..]);
            if (bytesRead == 0)
            {
                break;
            }

            totalRead += bytesRead;
        }

        return totalRead;
    }
}
