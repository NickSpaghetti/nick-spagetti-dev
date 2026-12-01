using System.Globalization;
using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public interface IMediaService
{
    ValueTask<MediaUploadResult> UploadImageAsync(
        ReadOnlyMemory<byte> content,
        string? altText,
        CancellationToken cancellationToken = default);
}

public sealed partial class MediaService(
    IMediaStorageDataAccess storageBroker,
    TimeProvider timeProvider,
    ILogger<MediaService> logger) : IMediaService
{
    public const int MaxImageBytes = 10 * 1024 * 1024; // 10 MiB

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
}
