namespace NickSpaghetti.Web.DataAccess;

public sealed class MediaStorageOptions
{
    public string? EndpointUrl { get; set; }
    public string? BucketName { get; set; }
    public string? AccessKeyId { get; set; }
    public string? SecretAccessKey { get; set; }
    public string? PublicBaseUrl { get; set; }
    public string? Region { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(EndpointUrl)
        && !string.IsNullOrWhiteSpace(BucketName)
        && !string.IsNullOrWhiteSpace(AccessKeyId)
        && !string.IsNullOrWhiteSpace(SecretAccessKey)
        && !string.IsNullOrWhiteSpace(PublicBaseUrl)
        && !string.IsNullOrWhiteSpace(Region);
}
