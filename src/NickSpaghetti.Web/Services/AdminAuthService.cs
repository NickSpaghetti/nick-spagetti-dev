using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public sealed partial class AdminAuthService(
    ICloudflareJwksDataAccess jwksDataAccess,
    IOptions<AdminAuthOptions> authOptions,
    TimeProvider timeProvider,
    ILogger<AdminAuthService> logger) : IAdminAuthService, IDisposable
{
    private static readonly TimeSpan ForcedRefreshCooldown = TimeSpan.FromSeconds(30);

    private readonly AdminAuthOptions _options = authOptions.Value;
    private readonly byte[]? _expectedApiTokenHash = string.IsNullOrWhiteSpace(authOptions.Value.ApiToken)
        ? null
        : SHA256.HashData(Encoding.UTF8.GetBytes(authOptions.Value.ApiToken));
    private readonly SemaphoreSlim _jwksLock = new(1, 1);
    private Dictionary<string, RSAParameters>? _cachedKeys;
    private DateTimeOffset _cacheExpiresAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastForcedRefreshAt = DateTimeOffset.MinValue;

    public void Dispose() => _jwksLock.Dispose();

    public AuthResult VerifyApiBearerToken(ReadOnlySpan<char> authorizationHeader)
    {
        if (_expectedApiTokenHash is null)
        {
            return new UnauthorizedError("Admin API token is not configured.");
        }

        const string prefix = "Bearer ";
        if (!authorizationHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return new UnauthorizedError("Missing Bearer token.");
        }

        ReadOnlySpan<char> candidate = authorizationHeader[prefix.Length..].Trim();
        if (candidate.IsEmpty)
        {
            return new UnauthorizedError("Empty Bearer token.");
        }

        byte[] candidateHash = SHA256.HashData(Encoding.UTF8.GetBytes(candidate.ToString()));

        return CryptographicOperations.FixedTimeEquals(candidateHash, _expectedApiTokenHash)
            ? new AuthResult(new AuthenticatedAdmin("cli", "bearer"))
            : new UnauthorizedError("Invalid API token.");
    }

    public async ValueTask<AuthResult> VerifyCloudflareAccessAsync(string? jwtAssertion, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(jwtAssertion))
        {
            return _options.AllowDevBypass
                ? new AuthResult(new AuthenticatedAdmin("dev-local", "dev-bypass"))
                : new UnauthorizedError("Missing Cf-Access-Jwt-Assertion header.");
        }

        if (string.IsNullOrWhiteSpace(_options.TeamDomain) || string.IsNullOrWhiteSpace(_options.Audience))
        {
            return new UnauthorizedError("Cloudflare Access verification is not configured.");
        }

        string[] parts = jwtAssertion.Split('.');
        if (parts.Length != 3)
        {
            return new UnauthorizedError("Malformed JWT.");
        }

        JwtHeader? header;
        JwtPayload? payload;
        byte[] signatureBytes;

        try
        {
            byte[] headerBytes = Base64Url.DecodeFromChars(parts[0]);
            byte[] payloadBytes = Base64Url.DecodeFromChars(parts[1]);
            signatureBytes = Base64Url.DecodeFromChars(parts[2]);

            header = JsonSerializer.Deserialize(headerBytes, AuthJsonContext.Default.JwtHeader);
            payload = JsonSerializer.Deserialize(payloadBytes, AuthJsonContext.Default.JwtPayload);
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return new UnauthorizedError("Failed to decode JWT.");
        }

        if (header is null || payload is null || !string.Equals(header.Alg, "RS256", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(header.Kid))
        {
            return new UnauthorizedError("Unsupported JWT header.");
        }

        long nowUnix = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        if (payload.Exp <= nowUnix)
        {
            return new UnauthorizedError("JWT has expired.");
        }

        string expectedIssuer = $"https://{_options.TeamDomain.Trim().TrimEnd('/')}";
        if (!string.Equals(payload.Iss?.TrimEnd('/'), expectedIssuer, StringComparison.OrdinalIgnoreCase))
        {
            return new UnauthorizedError("Invalid JWT issuer.");
        }

        if (payload.Aud is null || !payload.Aud.Contains(_options.Audience, StringComparer.Ordinal))
        {
            return new UnauthorizedError("Invalid JWT audience.");
        }

        if (!string.IsNullOrWhiteSpace(_options.AllowedEmail)
            && !string.Equals(payload.Email, _options.AllowedEmail, StringComparison.OrdinalIgnoreCase))
        {
            return new UnauthorizedError("Email is not allowlisted.");
        }

        Dictionary<string, RSAParameters>? keys = await GetKeysAsync(expectedIssuer, forceRefresh: false, cancellationToken).ConfigureAwait(false);
        if (keys is null || !keys.TryGetValue(header.Kid, out RSAParameters rsaParams))
        {
            keys = await GetKeysAsync(expectedIssuer, forceRefresh: true, cancellationToken).ConfigureAwait(false);
            if (keys is null || !keys.TryGetValue(header.Kid, out rsaParams))
            {
                return new UnauthorizedError("Signing key not found in Cloudflare JWKS.");
            }
        }

        byte[] signingInput = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        using RSA rsa = RSA.Create();
        rsa.ImportParameters(rsaParams);

        bool signatureValid = rsa.VerifyData(signingInput, signatureBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (!signatureValid)
        {
            return new UnauthorizedError("Invalid JWT signature.");
        }

        return new AuthResult(new AuthenticatedAdmin(payload.Email ?? payload.Sub ?? "cf-access", "cloudflare-access"));
    }

    private async ValueTask<Dictionary<string, RSAParameters>?> GetKeysAsync(string issuerBaseUrl, bool forceRefresh, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        if (!forceRefresh && _cachedKeys is not null && now < _cacheExpiresAt)
        {
            return _cachedKeys;
        }

        if (forceRefresh && _cachedKeys is not null && now - _lastForcedRefreshAt < ForcedRefreshCooldown)
        {
            return _cachedKeys;
        }

        await _jwksLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            now = timeProvider.GetUtcNow();
            if (!forceRefresh && _cachedKeys is not null && now < _cacheExpiresAt)
            {
                return _cachedKeys;
            }

            if (forceRefresh && _cachedKeys is not null && now - _lastForcedRefreshAt < ForcedRefreshCooldown)
            {
                return _cachedKeys;
            }

            if (forceRefresh)
            {
                _lastForcedRefreshAt = now;
            }

            string jwksJson = !string.IsNullOrWhiteSpace(_options.StaticJwksJson)
                ? _options.StaticJwksJson
                : await jwksDataAccess.FetchJwksJsonAsync(new Uri($"{issuerBaseUrl}/cdn-cgi/access/certs"), cancellationToken).ConfigureAwait(false);

            JwksDocument? doc = JsonSerializer.Deserialize(jwksJson, AuthJsonContext.Default.JwksDocument);
            if (doc?.Keys is null)
            {
                return null;
            }

            Dictionary<string, RSAParameters> parsed = new(StringComparer.Ordinal);
            foreach (JwkKey key in doc.Keys)
            {
                if (string.IsNullOrWhiteSpace(key.Kid) || string.IsNullOrWhiteSpace(key.N) || string.IsNullOrWhiteSpace(key.E))
                {
                    continue;
                }

                parsed[key.Kid] = new RSAParameters
                {
                    Modulus = Base64Url.DecodeFromChars(key.N),
                    Exponent = Base64Url.DecodeFromChars(key.E),
                };
            }

            _cachedKeys = parsed;
            _cacheExpiresAt = now.AddMinutes(15);
            return parsed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogJwksFetchFailed(logger, ex);
            return null;
        }
        finally
        {
            _jwksLock.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to fetch or parse Cloudflare Access JWKS")]
    private static partial void LogJwksFetchFailed(ILogger logger, Exception exception);
}

internal sealed record JwtHeader(
    [property: JsonPropertyName("alg")] string? Alg,
    [property: JsonPropertyName("kid")] string? Kid);

internal sealed record JwtPayload(
    [property: JsonPropertyName("iss")] string? Iss,
    [property: JsonPropertyName("sub")] string? Sub,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("exp")] long Exp,
    [property: JsonPropertyName("aud")] string[]? Aud);

internal sealed record JwksDocument(
    [property: JsonPropertyName("keys")] JwkKey[]? Keys);

internal sealed record JwkKey(
    [property: JsonPropertyName("kid")] string? Kid,
    [property: JsonPropertyName("kty")] string? Kty,
    [property: JsonPropertyName("n")] string? N,
    [property: JsonPropertyName("e")] string? E);

[JsonSerializable(typeof(JwtHeader))]
[JsonSerializable(typeof(JwtPayload))]
[JsonSerializable(typeof(JwksDocument))]
internal sealed partial class AuthJsonContext : JsonSerializerContext;
