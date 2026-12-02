using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NSubstitute;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class AdminAuthServiceTests
{
    private const string TeamDomain = "nickspaghetti.cloudflareaccess.com";
    private const string Audience = "test-aud-tag";
    private const string AllowedEmail = "nick@nickspaghetti.dev";

    [Fact]
    public async Task VerifyCloudflareAccessAsync_ValidRs256Jwt_ReturnsAuthenticatedAdmin()
    {
        using RSA rsa = RSA.Create(2048);
        string jwks = BuildJwksJson("key-1", rsa);
        using AdminAuthService service = CreateService(jwks);

        string jwt = SignJwt(rsa, "key-1", $"https://{TeamDomain}", Audience, AllowedEmail, DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds());
        AuthResult result = await service.VerifyCloudflareAccessAsync(jwt, TestContext.Current.CancellationToken);

        AuthenticatedAdmin admin = Assert.IsType<AuthenticatedAdmin>(result.Value);
        Assert.Equal(AllowedEmail, admin.Subject);
        Assert.Equal("cloudflare-access", admin.Method);
    }

    [Fact]
    public async Task VerifyCloudflareAccessAsync_WrongSignature_ReturnsUnauthorized()
    {
        using RSA trustedRsa = RSA.Create(2048);
        using RSA attackerRsa = RSA.Create(2048);
        string jwks = BuildJwksJson("key-1", trustedRsa);
        using AdminAuthService service = CreateService(jwks);

        string forgedJwt = SignJwt(attackerRsa, "key-1", $"https://{TeamDomain}", Audience, AllowedEmail, DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds());
        AuthResult result = await service.VerifyCloudflareAccessAsync(forgedJwt, TestContext.Current.CancellationToken);

        Assert.IsType<UnauthorizedError>(result.Value);
    }

    [Fact]
    public async Task VerifyCloudflareAccessAsync_ExpiredJwt_ReturnsUnauthorized()
    {
        using RSA rsa = RSA.Create(2048);
        string jwks = BuildJwksJson("key-1", rsa);
        using AdminAuthService service = CreateService(jwks);

        string expiredJwt = SignJwt(rsa, "key-1", $"https://{TeamDomain}", Audience, AllowedEmail, DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeSeconds());
        AuthResult result = await service.VerifyCloudflareAccessAsync(expiredJwt, TestContext.Current.CancellationToken);

        Assert.IsType<UnauthorizedError>(result.Value);
    }

    [Fact]
    public async Task VerifyCloudflareAccessAsync_WrongEmail_ReturnsUnauthorized()
    {
        using RSA rsa = RSA.Create(2048);
        string jwks = BuildJwksJson("key-1", rsa);
        using AdminAuthService service = CreateService(jwks);

        string jwt = SignJwt(rsa, "key-1", $"https://{TeamDomain}", Audience, "other@example.com", DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds());
        AuthResult result = await service.VerifyCloudflareAccessAsync(jwt, TestContext.Current.CancellationToken);

        Assert.IsType<UnauthorizedError>(result.Value);
    }

    [Fact]
    public async Task VerifyCloudflareAccessAsync_WrongAudience_ReturnsUnauthorized()
    {
        using RSA rsa = RSA.Create(2048);
        string jwks = BuildJwksJson("key-1", rsa);
        using AdminAuthService service = CreateService(jwks);

        string jwt = SignJwt(rsa, "key-1", $"https://{TeamDomain}", "wrong-aud", AllowedEmail, DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds());
        AuthResult result = await service.VerifyCloudflareAccessAsync(jwt, TestContext.Current.CancellationToken);

        Assert.IsType<UnauthorizedError>(result.Value);
    }

    [Fact]
    public void VerifyApiBearerToken_ValidAndInvalidTokens()
    {
        using AdminAuthService service = CreateService("{}");

        AuthResult valid = service.VerifyApiBearerToken("Bearer super-secret-token");
        Assert.IsType<AuthenticatedAdmin>(valid.Value);

        AuthResult wrong = service.VerifyApiBearerToken("Bearer wrong-token");
        Assert.IsType<UnauthorizedError>(wrong.Value);

        AuthResult missing = service.VerifyApiBearerToken(ReadOnlySpan<char>.Empty);
        Assert.IsType<UnauthorizedError>(missing.Value);
    }

    private static AdminAuthService CreateService(string jwksJson)
    {
        ICloudflareJwksDataAccess jwks = Substitute.For<ICloudflareJwksDataAccess>();
        jwks.FetchJwksJsonAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<string>(jwksJson));
        AdminAuthOptions options = new()
        {
            TeamDomain = TeamDomain,
            Audience = Audience,
            AllowedEmail = AllowedEmail,
            ApiToken = "super-secret-token",
            StaticJwksJson = null,
            AllowDevBypass = false,
        };
        return new AdminAuthService(jwks, Options.Create(options), TimeProvider.System, NullLogger<AdminAuthService>.Instance);
    }

    private static string BuildJwksJson(string kid, RSA rsa)
    {
        RSAParameters pub = rsa.ExportParameters(includePrivateParameters: false);
        return JsonSerializer.Serialize(new
        {
            keys = new[]
            {
                new
                {
                    kid,
                    kty = "RSA",
                    n = Base64Url.EncodeToString(pub.Modulus!),
                    e = Base64Url.EncodeToString(pub.Exponent!),
                },
            },
        });
    }

    private static string SignJwt(RSA rsa, string kid, string iss, string aud, string email, long exp)
    {
        string headerJson = JsonSerializer.Serialize(new { alg = "RS256", typ = "JWT", kid });
        string payloadJson = JsonSerializer.Serialize(new { iss, sub = "user-1", email, exp, aud = new[] { aud } });

        string headerB64 = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(headerJson));
        string payloadB64 = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payloadJson));
        string signingInput = $"{headerB64}.{payloadB64}";

        byte[] sig = rsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{signingInput}.{Base64Url.EncodeToString(sig)}";
    }
}
