using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace NickSpaghetti.Web.Services;

public sealed partial class CloudflareEdgeCachePurger(
    HttpClient httpClient,
    IOptions<EdgeCachePurgeOptions> options,
    ILogger<CloudflareEdgeCachePurger> logger) : IEdgeCachePurger
{
    private const int MaxFilesPerRequest = 100;
    private readonly EdgeCachePurgeOptions _options = options.Value;

    public async ValueTask PurgePathsAsync(IReadOnlyCollection<string> relativePaths, CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured || relativePaths.Count == 0)
        {
            return;
        }

        string origin = _options.CanonicalOrigin!.TrimEnd('/');
        string[] files = relativePaths
            .Where(static p => !string.IsNullOrWhiteSpace(p))
            .Select(p =>
            {
                string trimmed = p.Trim();
                return trimmed.StartsWith('/') ? $"{origin}{trimmed}" : $"{origin}/{trimmed}";
            })
            .Distinct(StringComparer.Ordinal)
            .Take(MaxFilesPerRequest)
            .ToArray();

        if (files.Length == 0)
        {
            return;
        }

        string payload = JsonSerializer.Serialize(
            new CloudflarePurgeFilesRequest(files),
            CloudflarePurgeJsonContext.Default.CloudflarePurgeFilesRequest);

        await SendPurgeAsync(payload, $"files({files.Length})", cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask PurgeHostAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured || !Uri.TryCreate(_options.CanonicalOrigin, UriKind.Absolute, out Uri? originUri))
        {
            return;
        }

        string payload = JsonSerializer.Serialize(
            new CloudflarePurgeHostsRequest([originUri.Host]),
            CloudflarePurgeJsonContext.Default.CloudflarePurgeHostsRequest);

        await SendPurgeAsync(payload, $"host({originUri.Host})", cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask SendPurgeAsync(string jsonPayload, string scopeDescription, CancellationToken cancellationToken)
    {
        try
        {
            Uri endpoint = new(_options.ApiBaseUri, $"zones/{Uri.EscapeDataString(_options.ZoneId!.Trim())}/purge_cache");
            using HttpRequestMessage request = new(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiToken!.Trim());

            using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogPurgeHttpError(logger, scopeDescription, (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogPurgeFailed(logger, scopeDescription, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cloudflare edge cache purge ({Scope}) returned HTTP {StatusCode}.")]
    private static partial void LogPurgeHttpError(ILogger logger, string scope, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cloudflare edge cache purge ({Scope}) failed.")]
    private static partial void LogPurgeFailed(ILogger logger, string scope, Exception exception);
}
