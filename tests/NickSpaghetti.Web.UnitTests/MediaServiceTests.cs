using Microsoft.Extensions.Logging.Abstractions;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class MediaServiceTests
{
    private static readonly byte[] ValidPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
    private static readonly byte[] ValidJpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
    private static readonly byte[] ValidWebpBytes = [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P'];
    private static readonly byte[] ValidGifBytes = [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', 0x01, 0x00];

    [Fact]
    public async Task UploadImageAsync_ValidPng_UploadsAndReturnsMarkdownSnippet()
    {
        FakeMediaStorageBroker broker = new(isConfigured: true);
        MediaService service = new(broker, TimeProvider.System, NullLogger<MediaService>.Instance);

        MediaUploadResult result = await service.UploadImageAsync(ValidPngBytes, "BeastCoast [boss]\narena", TestContext.Current.CancellationToken);

        UploadedMedia media = Assert.IsType<UploadedMedia>(result.Value);
        Assert.Equal("image/png", media.ContentType);
        Assert.StartsWith("posts/", media.Key, StringComparison.Ordinal);
        Assert.EndsWith(".png", media.Key, StringComparison.Ordinal);
        Assert.Equal($"![BeastCoast bossarena](https://media.nickspaghetti.dev/{media.Key})", media.MarkdownSnippet);
        Assert.Equal(1, broker.UploadCount);
    }

    [Fact]
    public void TryDetectImageFormat_RecognizesPngJpegWebpGif_AndRejectsHtml()
    {
        Assert.True(MediaService.TryDetectImageFormat(ValidPngBytes, out string pngType, out string pngExt));
        Assert.Equal(("image/png", "png"), (pngType, pngExt));

        Assert.True(MediaService.TryDetectImageFormat(ValidJpegBytes, out string jpgType, out string jpgExt));
        Assert.Equal(("image/jpeg", "jpg"), (jpgType, jpgExt));

        Assert.True(MediaService.TryDetectImageFormat(ValidWebpBytes, out string webpType, out string webpExt));
        Assert.Equal(("image/webp", "webp"), (webpType, webpExt));

        Assert.True(MediaService.TryDetectImageFormat(ValidGifBytes, out string gifType, out string gifExt));
        Assert.Equal(("image/gif", "gif"), (gifType, gifExt));

        byte[] disguisedHtml = "<script>alert(1)</script>"u8.ToArray();
        Assert.False(MediaService.TryDetectImageFormat(disguisedHtml, out _, out _));
    }

    [Fact]
    public async Task UploadImageAsync_DisguisedNonImage_ReturnsValidationErrorWithoutCallingBroker()
    {
        FakeMediaStorageBroker broker = new(isConfigured: true);
        MediaService service = new(broker, TimeProvider.System, NullLogger<MediaService>.Instance);

        MediaUploadResult result = await service.UploadImageAsync("<svg onload=alert(1)>"u8.ToArray(), "bad", TestContext.Current.CancellationToken);

        Assert.IsType<MediaValidationException>(result.Value);
        Assert.Equal(0, broker.UploadCount);
    }

    [Fact]
    public async Task UploadImageAsync_UnconfiguredBroker_ReturnsDependencyError()
    {
        FakeMediaStorageBroker broker = new(isConfigured: false);
        MediaService service = new(broker, TimeProvider.System, NullLogger<MediaService>.Instance);

        MediaUploadResult result = await service.UploadImageAsync(ValidPngBytes, "test", TestContext.Current.CancellationToken);

        MediaDependencyException dep = Assert.IsType<MediaDependencyException>(result.Value);
        Assert.IsType<MediaStorageNotConfiguredException>(dep.InnerException);
    }

    private sealed class FakeMediaStorageBroker(bool isConfigured) : IMediaStorageDataAccess
    {
        public bool IsConfigured => isConfigured;
        public int UploadCount { get; private set; }

        public ValueTask<string> UploadObjectAsync(
            string objectKey,
            ReadOnlyMemory<byte> content,
            string contentType,
            CancellationToken cancellationToken = default)
        {
            UploadCount++;
            return ValueTask.FromResult($"https://media.nickspaghetti.dev/{objectKey}");
        }

        public ValueTask EnsureBucketReadyAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }
}
