using Microsoft.Extensions.Logging.Abstractions;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NSubstitute;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class MediaServiceTests
{
    private static readonly byte[] ValidPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
    private static readonly byte[] ValidJpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
    private static readonly byte[] ValidWebpBytes = [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P'];
    private static readonly byte[] ValidGifBytes = [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', 0x01, 0x00];

    [Theory]
    [MemberData(nameof(SupportedImagePayloads))]
    public async Task UploadImageAsync_SupportedImage_UploadsWithDetectedContentTypeAndSanitizedMarkdown(
        byte[] payload,
        string expectedContentType,
        string expectedExtension)
    {
        IMediaStorageDataAccess storage = Substitute.For<IMediaStorageDataAccess>();
        storage.IsConfigured.Returns(true);
        storage.UploadObjectAsync(Arg.Any<string>(), Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => new ValueTask<string>($"https://media.nickspaghetti.dev/{call.ArgAt<string>(0)}"));

        MediaService service = new(storage, TimeProvider.System, NullLogger<MediaService>.Instance);
        MediaUploadResult result = await service.UploadImageAsync(payload, "BeastCoast [boss]\narena", TestContext.Current.CancellationToken);

        UploadedMedia media = Assert.IsType<UploadedMedia>(result.Value);
        Assert.Equal(expectedContentType, media.ContentType);
        Assert.StartsWith("posts/", media.Key, StringComparison.Ordinal);
        Assert.EndsWith($".{expectedExtension}", media.Key, StringComparison.Ordinal);
        Assert.Equal($"![BeastCoast bossarena](https://media.nickspaghetti.dev/{media.Key})", media.MarkdownSnippet);

        await storage.Received(1).UploadObjectAsync(
            media.Key,
            Arg.Is<ReadOnlyMemory<byte>>(m => m.ToArray().SequenceEqual(payload)),
            expectedContentType,
            Arg.Any<CancellationToken>());
    }

    public static TheoryData<byte[], string, string> SupportedImagePayloads => new()
    {
        { ValidPngBytes, "image/png", "png" },
        { ValidJpegBytes, "image/jpeg", "jpg" },
        { ValidWebpBytes, "image/webp", "webp" },
        { ValidGifBytes, "image/gif", "gif" },
    };

    [Theory]
    [InlineData("<svg onload=alert(1)>")]
    [InlineData("<script>alert(1)</script>")]
    public async Task UploadImageAsync_DisguisedNonImage_ReturnsValidationErrorWithoutUploading(string maliciousPayload)
    {
        IMediaStorageDataAccess storage = Substitute.For<IMediaStorageDataAccess>();
        storage.IsConfigured.Returns(true);
        MediaService service = new(storage, TimeProvider.System, NullLogger<MediaService>.Instance);

        MediaUploadResult result = await service.UploadImageAsync(System.Text.Encoding.UTF8.GetBytes(maliciousPayload), "bad", TestContext.Current.CancellationToken);

        Assert.IsType<MediaValidationException>(result.Value);
        await storage.DidNotReceiveWithAnyArgs().UploadObjectAsync(default!, default, default!, default);
    }

    [Fact]
    public async Task UploadImageAsync_UnconfiguredStorage_ReturnsDependencyErrorWithoutUploading()
    {
        IMediaStorageDataAccess storage = Substitute.For<IMediaStorageDataAccess>();
        storage.IsConfigured.Returns(false);
        MediaService service = new(storage, TimeProvider.System, NullLogger<MediaService>.Instance);

        MediaUploadResult result = await service.UploadImageAsync(ValidPngBytes, "test", TestContext.Current.CancellationToken);

        MediaDependencyException dep = Assert.IsType<MediaDependencyException>(result.Value);
        Assert.IsType<MediaStorageNotConfiguredException>(dep.InnerException);
        await storage.DidNotReceiveWithAnyArgs().UploadObjectAsync(default!, default, default!, default);
    }
}
