using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Xunit;

namespace NickSpaghetti.Web.IntegrationTests;

public sealed partial class HealthEndpointTests
{
    [GeneratedRegex("""<meta name="csrf-token" content="([^"]+)"\s*/?>""")]
    private static partial Regex CsrfMetaRegex();

    [Fact]
    public async Task WebContainer_WithSqld_ServesPagesAdminAuthCsrfAndSoftDelete()
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(90));
        CancellationToken ct = cts.Token;

        IDistributedApplicationTestingBuilder appHost =
            await DistributedApplicationTestingBuilder.CreateAsync<Projects.NickSpaghetti_AppHost>(ct);

        await using DistributedApplication app = await appHost.BuildAsync(ct);
        await app.StartAsync(ct);

        await app.ResourceNotifications.WaitForResourceHealthyAsync("sqld", ct);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("web", ct);

        using HttpClient client = app.CreateHttpClient("web");

        // Health + Home + CSP
        HttpResponseMessage healthResponse = await client.GetAsync("/healthz", ct);
        Assert.Equal(HttpStatusCode.OK, healthResponse.StatusCode);

        HttpResponseMessage homeResponse = await client.GetAsync("/", ct);
        Assert.Equal(HttpStatusCode.OK, homeResponse.StatusCode);
        Assert.True(homeResponse.Headers.Contains("Content-Security-Policy"));
        string homeHtml = await homeResponse.Content.ReadAsStringAsync(ct);
        Assert.Contains("Nick Spaghetti", homeHtml, StringComparison.Ordinal);

        // HTMX partial swap on /projects
        using HttpRequestMessage htmxProjectsReq = new(HttpMethod.Get, "/projects?category=software");
        htmxProjectsReq.Headers.Add("HX-Request", "true");
        HttpResponseMessage htmxProjectsRes = await client.SendAsync(htmxProjectsReq, ct);
        Assert.Equal(HttpStatusCode.OK, htmxProjectsRes.StatusCode);
        string partialHtml = await htmxProjectsRes.Content.ReadAsStringAsync(ct);
        Assert.DoesNotContain("<!DOCTYPE html>", partialHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("nick-spagetti-dev", partialHtml, StringComparison.Ordinal);

        // RSS feed
        HttpResponseMessage rssResponse = await client.GetAsync("/rss.xml", ct);
        Assert.Equal(HttpStatusCode.OK, rssResponse.StatusCode);
        string rssXml = await rssResponse.Content.ReadAsStringAsync(ct);
        Assert.Contains("<rss version=\"2.0\">", rssXml, StringComparison.Ordinal);

        // Admin API auth: missing & invalid Bearer token -> 401
        using StringContent newPostJson = new(
            """{"slug":"temp-cli-post","title":"CLI Post","summary":"From test","bodyMarkdown":"# CLI","category":"devlog","isPublished":true}""",
            Encoding.UTF8,
            "application/json");
        HttpResponseMessage unauthCreate = await client.PostAsync("/api/admin/posts", newPostJson, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthCreate.StatusCode);

        // Admin API auth: valid Bearer token -> 201 Created, then soft-delete -> 200 -> 404 on public route
        using HttpRequestMessage authCreateReq = new(HttpMethod.Post, "/api/admin/posts")
        {
            Content = new StringContent(
                """{"slug":"temp-cli-post","title":"CLI Post","summary":"From test","bodyMarkdown":"# CLI","category":"devlog","isPublished":true}""",
                Encoding.UTF8,
                "application/json"),
        };
        authCreateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-local-admin-token");
        HttpResponseMessage authCreateRes = await client.SendAsync(authCreateReq, ct);
        Assert.Equal(HttpStatusCode.Created, authCreateRes.StatusCode);

        string createdJson = await authCreateRes.Content.ReadAsStringAsync(ct);
        using JsonDocument createdDoc = JsonDocument.Parse(createdJson);
        string createdId = createdDoc.RootElement.GetProperty("id").GetString()!;

        HttpResponseMessage publicPostRes = await client.GetAsync("/posts/temp-cli-post", ct);
        Assert.Equal(HttpStatusCode.OK, publicPostRes.StatusCode);

        using HttpRequestMessage deleteReq = new(HttpMethod.Delete, $"/api/admin/posts/{createdId}");
        deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "dev-local-admin-token");
        HttpResponseMessage deleteRes = await client.SendAsync(deleteReq, ct);
        Assert.Equal(HttpStatusCode.OK, deleteRes.StatusCode);

        HttpResponseMessage deletedPublicRes = await client.GetAsync("/posts/temp-cli-post", ct);
        Assert.Equal(HttpStatusCode.NotFound, deletedPublicRes.StatusCode);

        // Admin UI CSRF enforcement: POST /admin/preview without token -> 400; with Antiforgery token -> 200
        using FormUrlEncodedContent noCsrfBody = new([new KeyValuePair<string, string>("bodyMarkdown", "**hi**")]);
        HttpResponseMessage noCsrfRes = await client.PostAsync("/admin/preview", noCsrfBody, ct);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrfRes.StatusCode);

        HttpResponseMessage adminPageRes = await client.GetAsync("/admin", ct);
        Assert.Equal(HttpStatusCode.OK, adminPageRes.StatusCode);
        string adminHtml = await adminPageRes.Content.ReadAsStringAsync(ct);
        Match csrfMatch = CsrfMetaRegex().Match(adminHtml);
        Assert.True(csrfMatch.Success, "Expected csrf-token meta tag on /admin.");

        using HttpRequestMessage previewReq = new(HttpMethod.Post, "/admin/preview")
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("bodyMarkdown", "**hello**")]),
        };
        previewReq.Headers.Add("RequestVerificationToken", csrfMatch.Groups[1].Value);
        if (adminPageRes.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? cookies))
        {
            previewReq.Headers.Add("Cookie", string.Join("; ", cookies.Select(c => c.Split(';')[0])));
        }

        HttpResponseMessage previewRes = await client.SendAsync(previewReq, ct);
        Assert.Equal(HttpStatusCode.OK, previewRes.StatusCode);
        string previewHtml = await previewRes.Content.ReadAsStringAsync(ct);
        Assert.Contains("<strong>hello</strong>", previewHtml, StringComparison.Ordinal);
    }
}
