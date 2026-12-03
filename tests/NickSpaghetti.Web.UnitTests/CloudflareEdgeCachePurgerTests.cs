using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class CloudflareEdgeCachePurgerTests
{
    [Fact]
    public async Task PurgePathsAsync_WhenUnconfigured_DoesNotSendHttpRequest()
    {
        StubHttpMessageHandler handler = new((_, _) => throw new InvalidOperationException("Should not call HTTP when unconfigured."));
        using HttpClient client = new(handler);
        CloudflareEdgeCachePurger purger = new(
            client,
            Options.Create(new EdgeCachePurgeOptions()),
            NullLogger<CloudflareEdgeCachePurger>.Instance);

        await purger.PurgePathsAsync(["/", "/projects"], TestContext.Current.CancellationToken);
        await purger.PurgeHostAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task PurgePathsAsync_SendsBearerAuthAndDeduplicatedAbsoluteUrls()
    {
        HttpRequestMessage? capturedRequest = null;
        string? capturedBody = null;

        StubHttpMessageHandler handler = new(async (req, ct) =>
        {
            capturedRequest = req;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"success":true}"""),
            };
        });

        using HttpClient client = new(handler);
        CloudflareEdgeCachePurger purger = new(
            client,
            Options.Create(new EdgeCachePurgeOptions
            {
                ZoneId = "zone123",
                ApiToken = "cf-purge-token",
                CanonicalOrigin = "https://nickspaghetti.dev/",
            }),
            NullLogger<CloudflareEdgeCachePurger>.Instance);

        await purger.PurgePathsAsync(
            ["/", "/projects/open-crank-mcp", "projects/open-crank-mcp", "/projects?category=software", " "],
            TestContext.Current.CancellationToken);

        Assert.Equal(1, handler.CallCount);
        Assert.NotNull(capturedRequest);
        Assert.Equal(HttpMethod.Post, capturedRequest.Method);
        Assert.Equal("https://api.cloudflare.com/client/v4/zones/zone123/purge_cache", capturedRequest.RequestUri!.ToString());
        Assert.Equal("Bearer", capturedRequest.Headers.Authorization?.Scheme);
        Assert.Equal("cf-purge-token", capturedRequest.Headers.Authorization?.Parameter);

        using JsonDocument doc = JsonDocument.Parse(capturedBody!);
        string[] files = doc.RootElement.GetProperty("files").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(
            [
                "https://nickspaghetti.dev/",
                "https://nickspaghetti.dev/projects/open-crank-mcp",
                "https://nickspaghetti.dev/projects?category=software",
            ],
            files);
    }

    [Fact]
    public async Task PurgeHostAsync_PurgesOnlyConfiguredHostnameNotEntireZone()
    {
        string? capturedBody = null;
        StubHttpMessageHandler handler = new(async (req, ct) =>
        {
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        using HttpClient client = new(handler);
        CloudflareEdgeCachePurger purger = new(
            client,
            Options.Create(new EdgeCachePurgeOptions
            {
                ZoneId = "zone123",
                ApiToken = "cf-purge-token",
                CanonicalOrigin = "https://dev.nickspaghetti.dev",
            }),
            NullLogger<CloudflareEdgeCachePurger>.Instance);

        await purger.PurgeHostAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, handler.CallCount);
        using JsonDocument doc = JsonDocument.Parse(capturedBody!);
        Assert.False(doc.RootElement.TryGetProperty("purge_everything", out _));
        string[] hosts = doc.RootElement.GetProperty("hosts").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(["dev.nickspaghetti.dev"], hosts);
    }

    [Fact]
    public async Task PurgePathsAsync_WhenCloudflareFailsOrThrows_SwallowsErrorBestEffort()
    {
        StubHttpMessageHandler errorHandler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        using HttpClient errorClient = new(errorHandler);
        CloudflareEdgeCachePurger errorPurger = new(
            errorClient,
            Options.Create(new EdgeCachePurgeOptions
            {
                ZoneId = "zone123",
                ApiToken = "cf-purge-token",
                CanonicalOrigin = "https://nickspaghetti.dev",
            }),
            NullLogger<CloudflareEdgeCachePurger>.Instance);

        await errorPurger.PurgePathsAsync(["/"], TestContext.Current.CancellationToken);
        Assert.Equal(1, errorHandler.CallCount);

        StubHttpMessageHandler throwingHandler = new((_, _) => throw new HttpRequestException("DNS failure"));
        using HttpClient throwingClient = new(throwingHandler);
        CloudflareEdgeCachePurger throwingPurger = new(
            throwingClient,
            Options.Create(new EdgeCachePurgeOptions
            {
                ZoneId = "zone123",
                ApiToken = "cf-purge-token",
                CanonicalOrigin = "https://nickspaghetti.dev",
            }),
            NullLogger<CloudflareEdgeCachePurger>.Instance);

        await throwingPurger.PurgeHostAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, throwingHandler.CallCount);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return handler(request, cancellationToken);
        }
    }
}
