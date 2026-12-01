using System.Globalization;
using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public sealed partial class MediaService(
    IMediaStorageDataAccess storageBroker,
    TimeProvider timeProvider,
    ILogger<MediaService> logger) : IMediaService
{
    public const int MaxImageBytes = 10 * 1024 * 1024; // 10 MiB
    public const long MaxUploadRequestBytes = MaxImageBytes + (256 * 1024);

    private static readonly SemaphoreSlim UploadConcurrencyGate = new(2, 2);

    public async ValueTask<IDisposable> AcquireUploadSlotAsync(CancellationToken cancellationToken = default)
    {
        await UploadConcurrencyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new UploadSlotLease(UploadConcurrencyGate);
    }

    public ValueTask<MediaUploadResult> UploadImageAsync(
        ReadOnlyMemory<byte> content,
        string? altText,
        CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            if (!storageBroker.IsConfigured)
            {
                throw new MediaStorageNotConfiguredException();
            }

            (string contentType, string extension) = ValidateAndDetectImageType(content.Span);
            string safeAlt = SanitizeAltText(altText);

            DateTimeOffset now = timeProvider.GetUtcNow();
            string year = now.ToString("yyyy", CultureInfo.InvariantCulture);
            string month = now.ToString("MM", CultureInfo.InvariantCulture);
            string objectKey = $"posts/{year}/{month}/{NanoId.NewId()}.{extension}";

            string publicUrl = await storageBroker
                .UploadObjectAsync(objectKey, content, contentType, cancellationToken)
                .ConfigureAwait(false);

            string markdownSnippet = $"![{safeAlt}]({publicUrl})";
            return new UploadedMedia(objectKey, publicUrl, markdownSnippet, contentType, content.Length);
        }, "upload-image");

    public async ValueTask<MediaUploadResult> UploadFormFileAsync(
        IFormFile? file,
        string? altText,
        CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0)
        {
            InvalidMediaException empty = new();
            empty.UpsertError("file", "Please select an image file.");
            return new MediaValidationException(empty);
        }

        if (file.Length > MaxImageBytes)
        {
            InvalidMediaException tooLarge = new();
            tooLarge.UpsertError("file", $"Image must be {MaxImageBytes / (1024 * 1024)} MiB or smaller.");
            return new MediaValidationException(tooLarge);
        }

        byte[] buffer = new byte[file.Length];
        await using (Stream uploadStream = file.OpenReadStream())
        {
            await uploadStream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        return await UploadImageAsync(buffer, altText, cancellationToken).ConfigureAwait(false);
    }

    private sealed class UploadSlotLease(SemaphoreSlim gate) : IDisposable
    {
        private int _disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                gate.Release();
            }
        }
    }
}
