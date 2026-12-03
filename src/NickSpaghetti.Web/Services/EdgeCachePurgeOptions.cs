namespace NickSpaghetti.Web.Services;

public sealed class EdgeCachePurgeOptions
{
    public string? ZoneId { get; set; }
    public string? ApiToken { get; set; }
    public string? CanonicalOrigin { get; set; }
    public Uri ApiBaseUri { get; set; } = new("https://api.cloudflare.com/client/v4/");

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ZoneId)
        && !string.IsNullOrWhiteSpace(ApiToken)
        && !string.IsNullOrWhiteSpace(CanonicalOrigin)
        && Uri.TryCreate(CanonicalOrigin, UriKind.Absolute, out _);
}
