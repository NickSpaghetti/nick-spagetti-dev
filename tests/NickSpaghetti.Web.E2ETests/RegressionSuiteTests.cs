using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Playwright;
using Xunit;

namespace NickSpaghetti.Web.E2ETests;

[Collection(E2ESuite.Name)]
[Trait("Suite", "Regression")]
public sealed class RegressionSuiteTests(ProdAppFixture fixture)
{
    [Fact]
    public async Task LiveDomCrawler_DetectsUnintendedFlowsBoundaryLeaksAndBrokenHtmxPartials()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        SortedSet<string> normalizedEdges = new(StringComparer.Ordinal);
        HashSet<string> discoveredHxGetUrls = new(StringComparer.Ordinal);

        // 1. Crawl public surface unauthenticated — assert zero /admin leaks
        (IBrowserContext pubCtx, IPage pubPage) = await fixture.NewPublicPageAsync();
        await using (pubCtx)
        {
            List<string> pubEdges = await CrawlSurfaceAsync(
                pubPage,
                ["/", "/projects", "/devlogs", "/about"],
                normalizedEdges,
                discoveredHxGetUrls,
                forbidAdminLinks: true);
            Assert.NotEmpty(pubEdges);
        }

        // 2. Crawl admin surface authenticated with RS256 JWT
        (IBrowserContext adminCtx, IPage adminPage) = await fixture.NewAdminPageAsync();
        await using (adminCtx)
        {
            List<string> adminEdges = await CrawlSurfaceAsync(
                adminPage,
                ["/admin", "/admin?tab=projects", "/admin?tab=tags", "/admin?tab=backup"],
                normalizedEdges,
                discoveredHxGetUrls,
                forbidAdminLinks: false);
            Assert.NotEmpty(adminEdges);
        }

        // 3. Verify every discovered hx-get endpoint returns 200 OK partial HTML (no <!DOCTYPE html>)
        using HttpClient http = new();
        foreach (string hxUrl in discoveredHxGetUrls)
        {
            using HttpRequestMessage req = new(HttpMethod.Get, $"{fixture.BaseUrl}{hxUrl}");
            req.Headers.Add("HX-Request", "true");
            if (hxUrl.StartsWith("/admin", StringComparison.Ordinal))
            {
                req.Headers.Add("Cf-Access-Jwt-Assertion", fixture.AdminJwt);
            }

            using HttpResponseMessage res = await http.SendAsync(req, ct);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            string body = await res.Content.ReadAsStringAsync(ct);
            Assert.False(
                body.Contains("<!DOCTYPE html>", StringComparison.OrdinalIgnoreCase),
                $"HTMX partial {hxUrl} returned a full HTML document instead of a partial.");
        }

        // 4. Write normalized Mermaid graph to gitignored .userflows/flows.mmd
        StringBuilder sb = new();
        sb.AppendLine("flowchart LR");
        foreach (string edge in normalizedEdges)
        {
            sb.AppendLine(edge);
        }

        string actualMermaid = sb.ToString();
        string hiddenDir = Path.Combine(fixture.RepoRoot, ".userflows");
        Directory.CreateDirectory(hiddenDir);
        await File.WriteAllTextAsync(Path.Combine(hiddenDir, "flows.mmd"), actualMermaid, ct);

        // 5. Diff against committed baseline to catch unintended new or missing flows
        string baselinePath = Path.Combine(fixture.RepoRoot, "tests", "NickSpaghetti.Web.E2ETests", "expected-flows.mmd");
        bool updateBaseline = string.Equals(Environment.GetEnvironmentVariable("UPDATE_USERFLOWS"), "1", StringComparison.Ordinal);

        if (updateBaseline || !File.Exists(baselinePath))
        {
            await File.WriteAllTextAsync(baselinePath, actualMermaid, ct);
            return;
        }

        string expectedMermaid = await File.ReadAllTextAsync(baselinePath, ct);
        HashSet<string> expectedLines = ParseEdges(expectedMermaid);
        HashSet<string> actualLines = ParseEdges(actualMermaid);

        List<string> unexpected = actualLines.Except(expectedLines, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        List<string> missing = expectedLines.Except(actualLines, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        if (unexpected.Count > 0 || missing.Count > 0)
        {
            StringBuilder diff = new();
            diff.AppendLine("User flow graph drifted from tests/NickSpaghetti.Web.E2ETests/expected-flows.mmd.");
            diff.AppendLine("If intentional, run: UPDATE_USERFLOWS=1 make test-e2e");
            foreach (string u in unexpected)
            {
                diff.AppendLine(CultureInfo.InvariantCulture, $"  + UNEXPECTED: {u}");
            }

            foreach (string m in missing)
            {
                diff.AppendLine(CultureInfo.InvariantCulture, $"  - MISSING   : {m}");
            }

            Assert.Fail(diff.ToString());
        }
    }

    [Fact]
    public async Task Regression_UnauthenticatedAdminReturns401_AndOpenApiReturns404InProd()
    {
        using HttpClient http = new();

        HttpResponseMessage adminRes = await http.GetAsync($"{fixture.BaseUrl}/admin", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, adminRes.StatusCode);

        HttpResponseMessage openApiRes = await http.GetAsync($"{fixture.BaseUrl}/openapi/v1.json", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, openApiRes.StatusCode);

        // Verify X-Forwarded-Proto: https emits Secure antiforgery cookie & HSTS behind TLS-terminating ingress
        using HttpRequestMessage forwardedAdminReq = new(HttpMethod.Get, $"{fixture.BaseUrl}/admin");
        forwardedAdminReq.Headers.Add("Cf-Access-Jwt-Assertion", fixture.AdminJwt);
        forwardedAdminReq.Headers.Add("X-Forwarded-Proto", "https");
        using HttpResponseMessage forwardedAdminRes = await http.SendAsync(forwardedAdminReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, forwardedAdminRes.StatusCode);
        Assert.True(forwardedAdminRes.Headers.TryGetValues("Strict-Transport-Security", out _));
        Assert.True(forwardedAdminRes.Headers.CacheControl?.NoStore == true);
        Assert.True(forwardedAdminRes.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? cookies));
        Assert.Contains(cookies!, static c => c.Contains(".AspNetCore.Antiforgery", StringComparison.Ordinal) && c.Contains("secure", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(cookies!, static c => c.StartsWith("__Host-ns_admin_ui=1;", StringComparison.Ordinal) && c.Contains("secure", StringComparison.OrdinalIgnoreCase));

        // Verify /admin/ui/posts/{slug}/edit-link rejects anonymous requests without Set-Cookie and serves private/no-store JSON to admins
        using HttpResponseMessage anonEditLinkRes = await http.GetAsync($"{fixture.BaseUrl}/admin/ui/posts/hello-beastcoast/edit-link", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, anonEditLinkRes.StatusCode);
        Assert.True(anonEditLinkRes.Headers.CacheControl?.NoStore == true);
        Assert.False(anonEditLinkRes.Headers.Contains("Set-Cookie"));

        using HttpRequestMessage authEditLinkReq = new(HttpMethod.Get, $"{fixture.BaseUrl}/admin/ui/posts/hello-beastcoast/edit-link");
        authEditLinkReq.Headers.Add("Cf-Access-Jwt-Assertion", fixture.AdminJwt);
        using HttpResponseMessage authEditLinkRes = await http.SendAsync(authEditLinkReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, authEditLinkRes.StatusCode);
        Assert.True(authEditLinkRes.Headers.CacheControl?.NoStore == true);
        string editLinkBody = await authEditLinkRes.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"id\":\"", editLinkBody, StringComparison.Ordinal);

        // Verify /admin/ui/client-errors requires auth + X-Requested-With: fetch and returns 204
        using HttpRequestMessage anonClientErrReq = new(HttpMethod.Post, $"{fixture.BaseUrl}/admin/ui/client-errors")
        {
            Content = new StringContent("{\"source\":\"admin-edit\",\"path\":\"/posts/hello-beastcoast\",\"message\":\"test\"}", System.Text.Encoding.UTF8, "application/json"),
        };
        using HttpResponseMessage anonClientErrRes = await http.SendAsync(anonClientErrReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, anonClientErrRes.StatusCode);

        using HttpRequestMessage missingHeaderErrReq = new(HttpMethod.Post, $"{fixture.BaseUrl}/admin/ui/client-errors")
        {
            Content = new StringContent("{\"source\":\"admin-edit\",\"path\":\"/posts/hello-beastcoast\",\"message\":\"test\"}", System.Text.Encoding.UTF8, "application/json"),
        };
        missingHeaderErrReq.Headers.Add("Cf-Access-Jwt-Assertion", fixture.AdminJwt);
        using HttpResponseMessage missingHeaderErrRes = await http.SendAsync(missingHeaderErrReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, missingHeaderErrRes.StatusCode);

        using HttpRequestMessage validClientErrReq = new(HttpMethod.Post, $"{fixture.BaseUrl}/admin/ui/client-errors")
        {
            Content = new StringContent("{\"source\":\"admin-edit\",\"path\":\"/posts/hello-beastcoast\",\"message\":\"test error\",\"status\":500}", System.Text.Encoding.UTF8, "application/json"),
        };
        validClientErrReq.Headers.Add("Cf-Access-Jwt-Assertion", fixture.AdminJwt);
        validClientErrReq.Headers.Add("X-Requested-With", "fetch");
        using HttpResponseMessage validClientErrRes = await http.SendAsync(validClientErrReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, validClientErrRes.StatusCode);
        Assert.True(validClientErrRes.Headers.CacheControl?.NoStore == true);

        // Verify public edge Cache-Control on full-page load and private/no-store on HTMX fragments
        using HttpResponseMessage devlogsRes = await http.GetAsync($"{fixture.BaseUrl}/devlogs", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, devlogsRes.StatusCode);
        Assert.Contains("s-maxage=300", devlogsRes.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("HX-Request", devlogsRes.Headers.Vary, StringComparer.OrdinalIgnoreCase);

        using HttpRequestMessage htmxReq = new(HttpMethod.Get, $"{fixture.BaseUrl}/devlogs");
        htmxReq.Headers.Add("HX-Request", "true");
        using HttpResponseMessage htmxRes = await http.SendAsync(htmxReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, htmxRes.StatusCode);
        Assert.True(htmxRes.Headers.CacheControl?.NoStore == true);

        // Verify /sitemap.xml and /rss.xml emit valid UTF-8 XML
        using HttpResponseMessage sitemapRes = await http.GetAsync($"{fixture.BaseUrl}/sitemap.xml", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, sitemapRes.StatusCode);
        string sitemapXml = await sitemapRes.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("encoding=\"utf-8\"", sitemapXml, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<List<string>> CrawlSurfaceAsync(
        IPage page,
        string[] entryRoutes,
        SortedSet<string> normalizedEdges,
        HashSet<string> discoveredHxGetUrls,
        bool forbidAdminLinks)
    {
        List<string> consoleErrors = [];
        List<string> pageErrors = [];
        List<string> foundForSurface = [];

        page.Console += (_, msg) =>
        {
            if (msg.Type == "error")
            {
                consoleErrors.Add(msg.Text);
            }
        };
        page.PageError += (_, err) => pageErrors.Add(err);

        HashSet<string> visited = new(StringComparer.Ordinal);
        Queue<string> queue = new(entryRoutes);

        while (queue.Count > 0)
        {
            string route = queue.Dequeue();
            if (!visited.Add(route))
            {
                continue;
            }

            IResponse? response = await page.GotoAsync($"{fixture.BaseUrl}{route}", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
            Assert.NotNull(response);
            Assert.True(response.Status < 400, $"Route {route} returned HTTP {response.Status}");

            string[][] edges = await page.EvaluateAsync<string[][]>("""
                () => {
                  const found = [];
                  for (const a of document.querySelectorAll('a[href]')) {
                    const href = a.getAttribute('href');
                    if (href && href.startsWith('/') && !href.startsWith('//')) {
                      found.push(['link', href]);
                    }
                  }
                  for (const el of document.querySelectorAll('[hx-get],[hx-post]')) {
                    const g = el.getAttribute('hx-get');
                    if (g && g.startsWith('/')) found.push(['hx-get', g]);
                    const p = el.getAttribute('hx-post');
                    if (p && p.startsWith('/')) found.push(['hx-post', p]);
                  }
                  for (const f of document.querySelectorAll('form[action]')) {
                    const act = f.getAttribute('action');
                    if (act && act.startsWith('/')) found.push(['form', act]);
                  }
                  return found;
                }
                """);

            string normalizedFrom = NormalizeRoute(route);
            string fromId = ToNodeId(normalizedFrom);

            foreach (string[] edge in edges)
            {
                string kind = edge[0];
                string target = edge[1];
                string targetPath = target.Split('?')[0];

                if (forbidAdminLinks && targetPath.StartsWith("/admin", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.Fail($"Public route {route} leaked an admin reference: [{kind}] {target}");
                }

                if (kind == "hx-get")
                {
                    discoveredHxGetUrls.Add(target);
                }

                string normalizedTarget = NormalizeRoute(targetPath);
                string toId = ToNodeId(normalizedTarget);
                string mermaidLine = $"  {fromId}[\"{normalizedFrom}\"] -->|{kind}| {toId}[\"{normalizedTarget}\"]";

                normalizedEdges.Add(mermaidLine);
                foundForSurface.Add(mermaidLine);

                if (kind == "link"
                    && !targetPath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                    && !targetPath.EndsWith("/export", StringComparison.OrdinalIgnoreCase)
                    && !visited.Contains(targetPath))
                {
                    queue.Enqueue(targetPath);
                }
            }
        }

        Assert.True(consoleErrors.Count == 0, $"Console errors:\n{string.Join('\n', consoleErrors)}");
        Assert.True(pageErrors.Count == 0, $"Page errors:\n{string.Join('\n', pageErrors)}");
        return foundForSurface;
    }

    private static string NormalizeRoute(string path)
    {
        string[] segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 2 && segments[0] is "posts" or "projects")
        {
            return $"/{segments[0]}/{{slug}}";
        }

        if (segments.Length == 4 && segments[0] == "admin" && segments[1] is "posts" or "projects" or "tags" && segments[3] is "edit" or "delete")
        {
            return $"/admin/{segments[1]}/{{id}}/{segments[3]}";
        }

        return path;
    }

    private static HashSet<string> ParseEdges(string mermaid) =>
        mermaid
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(static l => !l.StartsWith("flowchart", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

    private static string ToNodeId(string route)
    {
        if (route == "/")
        {
            return "home";
        }

        StringBuilder sb = new();
        foreach (char c in route.Trim('/'))
        {
            sb.Append(char.IsLetterOrDigit(c) ? c : '_');
        }

        return sb.Length == 0 ? "root" : sb.ToString();
    }
}
