namespace NickSpaghetti.Web.DataAccess;

public sealed record MediaStorageOptions(
    string? EndpointUrl,
    string? BucketName,
    string? AccessKeyId,
    string? SecretAccessKey,
    string? PublicBaseUrl,
    string Region = "auto")
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(EndpointUrl)
        && !string.IsNullOrWhiteSpace(BucketName)
        && !string.IsNullOrWhiteSpace(AccessKeyId)
        && !string.IsNullOrWhiteSpace(SecretAccessKey)
        && !string.IsNullOrWhiteSpace(PublicBaseUrl);
}
