using System.Text;
using NickSpaghetti.Web.Models.Exceptions;

namespace NickSpaghetti.Web.Services;

public sealed partial class MediaService
{
    private static (string ContentType, string Extension) ValidateAndDetectImageType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            InvalidMediaException ex = new();
            ex.UpsertError("file", "Image file is empty.");
            ex.ThrowIfContainsErrors();
        }

        if (bytes.Length > MaxImageBytes)
        {
            InvalidMediaException ex = new();
            ex.UpsertError("file", $"Image must be {MaxImageBytes / (1024 * 1024)} MiB or smaller.");
            ex.ThrowIfContainsErrors();
        }

        if (TryDetectImageFormat(bytes, out string contentType, out string extension))
        {
            return (contentType, extension);
        }

        InvalidMediaException unsupported = new();
        unsupported.UpsertError("file", "Unsupported image format. Allowed: PNG, JPEG, WebP, GIF.");
        unsupported.ThrowIfContainsErrors();
        return default;
    }

    public static bool TryDetectImageFormat(ReadOnlySpan<byte> bytes, out string contentType, out string extension)
    {
        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (bytes.Length >= 8
            && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            contentType = "image/png";
            extension = "png";
            return true;
        }

        // JPEG: FF D8 FF
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            contentType = "image/jpeg";
            extension = "jpg";
            return true;
        }

        // WebP: RIFF....WEBP
        if (bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
        {
            contentType = "image/webp";
            extension = "webp";
            return true;
        }

        // GIF: GIF87a or GIF89a
        if (bytes.Length >= 6
            && bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F'
            && bytes[3] == (byte)'8' && (bytes[4] == (byte)'7' || bytes[4] == (byte)'9') && bytes[5] == (byte)'a')
        {
            contentType = "image/gif";
            extension = "gif";
            return true;
        }

        contentType = string.Empty;
        extension = string.Empty;
        return false;
    }

    public static string SanitizeAltText(string? altText)
    {
        if (string.IsNullOrWhiteSpace(altText))
        {
            return "image";
        }

        ReadOnlySpan<char> trimmed = altText.AsSpan().Trim();
        StringBuilder sb = new(Math.Min(trimmed.Length, 120));
        foreach (char c in trimmed)
        {
            if (sb.Length >= 120)
            {
                break;
            }

            if (c is '[' or ']' or '\r' or '\n' or '\t')
            {
                continue;
            }

            sb.Append(c);
        }

        string cleaned = sb.ToString().Trim();
        return cleaned.Length == 0 ? "image" : cleaned;
    }
}
