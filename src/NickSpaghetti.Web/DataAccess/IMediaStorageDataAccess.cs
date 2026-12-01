namespace NickSpaghetti.Web.DataAccess;

public interface IMediaStorageDataAccess
{
    bool IsConfigured { get; }
    ValueTask<string> UploadObjectAsync(
        string objectKey,
        ReadOnlyMemory<byte> content,
        string contentType,
        CancellationToken cancellationToken = default);
    ValueTask EnsureBucketReadyAsync(CancellationToken cancellationToken = default);
}
