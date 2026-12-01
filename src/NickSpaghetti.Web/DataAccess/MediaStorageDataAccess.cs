using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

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

public sealed class S3MediaStorageDataAccess(
    IHttpClientFactory httpClientFactory,
    MediaStorageOptions options,
    TimeProvider timeProvider) : IMediaStorageDataAccess
{
    public bool IsConfigured => options.IsConfigured;

    public async ValueTask<string> UploadObjectAsync(
        string objectKey,
        ReadOnlyMemory<byte> content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (!options.IsConfigured)
        {
            throw new InvalidOperationException("Media storage is not configured.");
        }

        string trimmedKey = objectKey.TrimStart('/');
        Uri requestUri = BuildObjectUri(trimmedKey);

        using HttpRequestMessage request = new(HttpMethod.Put, requestUri)
        {
            Content = new ReadOnlyMemoryContent(content),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        request.Content.Headers.ContentLength = content.Length;
        request.Headers.CacheControl = new CacheControlHeaderValue
        {
            Public = true,
            MaxAge = TimeSpan.FromDays(365),
        };

        SignRequest(request, content.Span, timeProvider.GetUtcNow());

        HttpClient client = httpClientFactory.CreateClient("media-storage");
        using HttpResponseMessage response = await client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        return $"{options.PublicBaseUrl!.TrimEnd('/')}/{trimmedKey}";
    }

    public async ValueTask EnsureBucketReadyAsync(CancellationToken cancellationToken = default)
    {
        if (!options.IsConfigured)
        {
            return;
        }

        HttpClient client = httpClientFactory.CreateClient("media-storage");

        // 1. Create bucket if it doesn't exist (409 BucketAlreadyOwnedByYou / BucketAlreadyExists is OK)
        Uri bucketUri = BuildBucketUri();
        using (HttpRequestMessage createReq = new(HttpMethod.Put, bucketUri))
        {
            SignRequest(createReq, ReadOnlySpan<byte>.Empty, timeProvider.GetUtcNow());
            using HttpResponseMessage createRes = await client
                .SendAsync(createReq, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!createRes.IsSuccessStatusCode && createRes.StatusCode != HttpStatusCode.Conflict)
            {
                createRes.EnsureSuccessStatusCode();
            }
        }

        // 2. Apply anonymous public-read bucket policy so local RustFS image previews render directly in browser
        string bucket = options.BucketName!.Trim();
        string policyJson = $$"""
            {"Version":"2012-10-17","Statement":[{"Effect":"Allow","Principal":{"AWS":["*"]},"Action":["s3:GetObject"],"Resource":["arn:aws:s3:::{{bucket}}/*"]}]}
            """;
        byte[] policyBytes = Encoding.UTF8.GetBytes(policyJson);
        Uri policyUri = new($"{bucketUri}?policy=");
        using HttpRequestMessage policyReq = new(HttpMethod.Put, policyUri)
        {
            Content = new ByteArrayContent(policyBytes),
        };
        policyReq.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        SignRequest(policyReq, policyBytes, timeProvider.GetUtcNow());

        using HttpResponseMessage policyRes = await client
            .SendAsync(policyReq, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        policyRes.EnsureSuccessStatusCode();
    }

    private Uri BuildBucketUri()
    {
        string endpoint = options.EndpointUrl!.TrimEnd('/');
        string bucket = Uri.EscapeDataString(options.BucketName!.Trim());
        return new Uri($"{endpoint}/{bucket}");
    }

    private Uri BuildObjectUri(string trimmedKey)
    {
        string endpoint = options.EndpointUrl!.TrimEnd('/');
        string bucket = Uri.EscapeDataString(options.BucketName!.Trim());
        string[] segments = trimmedKey.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string encodedKey = string.Join('/', segments.Select(Uri.EscapeDataString));
        return new Uri($"{endpoint}/{bucket}/{encodedKey}");
    }

    private void SignRequest(HttpRequestMessage request, ReadOnlySpan<byte> payload, DateTimeOffset utcNow)
    {
        Uri uri = request.RequestUri!;
        string region = string.IsNullOrWhiteSpace(options.Region) ? "auto" : options.Region.Trim();
        const string service = "s3";

        string amzDate = utcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        string dateStamp = utcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        string payloadHash = ComputeSha256Hex(payload);
        string host = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";

        request.Headers.Host = host;
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHash);

        string canonicalUri = uri.AbsolutePath;
        string canonicalQueryString = BuildCanonicalQueryString(uri.Query);
        string canonicalHeaders = $"host:{host}\nx-amz-content-sha256:{payloadHash}\nx-amz-date:{amzDate}\n";
        const string signedHeaders = "host;x-amz-content-sha256;x-amz-date";

        string canonicalRequest = $"{request.Method.Method}\n{canonicalUri}\n{canonicalQueryString}\n{canonicalHeaders}\n{signedHeaders}\n{payloadHash}";
        string canonicalRequestHash = ComputeSha256Hex(Encoding.UTF8.GetBytes(canonicalRequest));

        string credentialScope = $"{dateStamp}/{region}/{service}/aws4_request";
        string stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{credentialScope}\n{canonicalRequestHash}";

        byte[] kDate = ComputeHmacSha256(Encoding.UTF8.GetBytes($"AWS4{options.SecretAccessKey}"), dateStamp);
        byte[] kRegion = ComputeHmacSha256(kDate, region);
        byte[] kService = ComputeHmacSha256(kRegion, service);
        byte[] kSigning = ComputeHmacSha256(kService, "aws4_request");
        string signature = Convert.ToHexStringLower(ComputeHmacSha256(kSigning, stringToSign));

        string authorization = $"AWS4-HMAC-SHA256 Credential={options.AccessKeyId}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
    }

    private static string BuildCanonicalQueryString(string rawQuery)
    {
        if (string.IsNullOrEmpty(rawQuery))
        {
            return string.Empty;
        }

        string trimmed = rawQuery.TrimStart('?');
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        string[] pairs = trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries);
        List<(string Key, string Value)> parsed = new(pairs.Length);
        foreach (string pair in pairs)
        {
            int eq = pair.IndexOf('=');
            if (eq < 0)
            {
                parsed.Add((Uri.EscapeDataString(Uri.UnescapeDataString(pair)), string.Empty));
            }
            else
            {
                string key = Uri.EscapeDataString(Uri.UnescapeDataString(pair[..eq]));
                string value = Uri.EscapeDataString(Uri.UnescapeDataString(pair[(eq + 1)..]));
                parsed.Add((key, value));
            }
        }

        parsed.Sort(static (a, b) =>
        {
            int cmp = StringComparer.Ordinal.Compare(a.Key, b.Key);
            return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Value, b.Value);
        });

        return string.Join('&', parsed.Select(static p => $"{p.Key}={p.Value}"));
    }

    private static string ComputeSha256Hex(ReadOnlySpan<byte> data)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(data, hash);
        return Convert.ToHexStringLower(hash);
    }

    private static byte[] ComputeHmacSha256(byte[] key, string data) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));
}
