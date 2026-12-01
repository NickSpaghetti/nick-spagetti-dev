using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public interface IMediaService
{
    ValueTask<IDisposable> AcquireUploadSlotAsync(CancellationToken cancellationToken = default);

    ValueTask<MediaUploadResult> UploadImageAsync(
        ReadOnlyMemory<byte> content,
        string? altText,
        CancellationToken cancellationToken = default);

    ValueTask<MediaUploadResult> UploadFormFileAsync(
        IFormFile? file,
        string? altText,
        CancellationToken cancellationToken = default);
}
