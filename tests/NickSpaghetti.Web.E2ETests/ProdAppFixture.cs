using System.Buffers.Text;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Playwright;
using Xunit;

namespace NickSpaghetti.Web.E2ETests;

[CollectionDefinition(Name)]
public sealed class E2ESuite : ICollectionFixture<ProdAppFixture>
{
    public const string Name = "ProdAppE2E";
}

public sealed class ProdAppFixture : IAsyncLifetime
{
    private const string TeamDomain = "e2e.cloudflareaccess.com";
    private const string Audience = "e2e-aud-tag";
    private const string AdminEmail = "nick@nickspaghetti.dev";

    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];
    private string _networkName = string.Empty;
    private string _sqldName = string.Empty;
    private string _webName = string.Empty;
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public string BaseUrl { get; private set; } = string.Empty;
    public string AdminJwt { get; private set; } = string.Empty;
    public string RepoRoot { get; private set; } = string.Empty;

    private static string ImageName =>
        Environment.GetEnvironmentVariable("PERF_IMAGE") ?? "ghcr.io/nickspaghetti/nick-spagetti-dev:local";

    public async ValueTask InitializeAsync()
    {
        RepoRoot = FindRepoRoot();
        _networkName = $"e2e-net-{_suffix}";
        _sqldName = $"e2e-sqld-{_suffix}";
        _webName = $"e2e-web-{_suffix}";

        using RSA rsa = RSA.Create(2048);
        string jwksJson = BuildJwksJson("e2e-key-1", rsa);
        AdminJwt = SignJwt(rsa, "e2e-key-1", $"https://{TeamDomain}", Audience, AdminEmail, DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds());

        await RunDockerAsync(["network", "create", _networkName]);

        await RunDockerAsync(
        [
            "run", "-d", "--rm",
            "--name", _sqldName,
            "--network", _networkName,
            "-e", "SQLD_NODE=primary",
            "-p", "127.0.0.1::8080",
            "ghcr.io/tursodatabase/libsql-server:latest",
        ]);

        int sqldPort = await GetMappedPortAsync(_sqldName, 8080);
        using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
        await WaitForHttpOkAsync(http, $"http://127.0.0.1:{sqldPort}/health", TimeSpan.FromSeconds(20));
        await SeedDatabaseAsync(http, sqldPort);

        int webPort = GetFreeTcpPort();
        BaseUrl = $"http://127.0.0.1:{webPort}";

        await RunDockerAsync(
        [
            "run", "-d", "--rm",
            "--name", _webName,
            "--network", _networkName,
            "--cpus=0.5",
            "--memory=512m",
            "-e", "ASPNETCORE_ENVIRONMENT=Production",
            "-e", $"TURSO_DATABASE_URL=http://{_sqldName}:8080",
            "-e", $"CF_ACCESS_TEAM_DOMAIN={TeamDomain}",
            "-e", $"CF_ACCESS_AUD={Audience}",
            "-e", $"CF_ACCESS_ALLOWED_EMAIL={AdminEmail}",
            "-e", $"CF_ACCESS_JWKS_JSON={jwksJson}",
            "-e", "ADMIN_API_TOKEN=e2e-admin-token",
            "-p", $"127.0.0.1:{webPort}:8080",
            ImageName,
        ]);

        await WaitForHttpOkAsync(http, $"{BaseUrl}/healthz", TimeSpan.FromSeconds(15));

        _playwright = await Playwright.CreateAsync();
        string? chromePath = FindSystemChromium();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
            ExecutablePath = chromePath,
            Args = ["--no-sandbox", "--disable-gpu"],
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();

        await TryRunDockerAsync(["rm", "-f", _webName]);
        await TryRunDockerAsync(["rm", "-f", _sqldName]);
        await TryRunDockerAsync(["network", "rm", _networkName]);
    }

    public async Task<(IBrowserContext Context, IPage Page)> NewPublicPageAsync()
    {
        IBrowserContext context = await _browser!.NewContextAsync();
        IPage page = await context.NewPageAsync();
        return (context, page);
    }

    public async Task<(IBrowserContext Context, IPage Page)> NewAdminPageAsync()
    {
        IBrowserContext context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            ExtraHTTPHeaders = new Dictionary<string, string>
            {
                ["Cf-Access-Jwt-Assertion"] = AdminJwt,
            },
        });
        IPage page = await context.NewPageAsync();
        return (context, page);
    }

    private async Task SeedDatabaseAsync(HttpClient http, int sqldPort)
    {
        string migrationsPath = Path.Combine(RepoRoot, "src", "NickSpaghetti.Migrations", "sql", "migrations.sql");
        string migrationSql = await File.ReadAllTextAsync(migrationsPath);

        List<string> statements = SplitSqlStatements(migrationSql);
        statements.Add("""
            INSERT INTO posts (id, slug, title, summary, body_markdown, category, published_at, created_at, updated_at, is_published, is_deleted)
            VALUES ('e2epost00001', 'hello-beastcoast', 'Building on .NET 11 Native AOT', 'First devlog summary.', '# Hello BeastCoast' || char(10) || char(10) || 'Seeded for E2E.' || char(10) || char(10) || '```rust' || char(10) || 'fn main() { println!("hi"); }' || char(10) || '```', 'devlog', '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', 1, 0)
            """);
        statements.Add("""
            INSERT INTO projects (id, slug, name, tagline, description_markdown, repo_url, category, tech_tags_json, featured_order, created_at, updated_at, is_published, is_deleted)
            VALUES ('e2eproj00001', 'nick-spagetti-dev', 'nick-spagetti-dev', 'Portfolio and BeastCoast devlog.', '# Portfolio\n\nBuilt on .NET 11.', 'https://github.com/NickSpaghetti/nick-spagetti-dev', 'software', '["C# 15","HTMX 4"]', 1, '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', 1, 0)
            """);
        statements.Add("""
            INSERT INTO tags (id, name, slug, created_at, updated_at, is_deleted)
            VALUES ('e2etag000001', 'dotnet', 'dotnet', '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', 0)
            """);
        statements.Add("""
            INSERT INTO tags (id, name, slug, created_at, updated_at, is_deleted)
            VALUES ('e2etag000002', 'homelab', 'homelab', '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', 0)
            """);
        statements.Add("INSERT INTO post_tags (post_id, tag_id) VALUES ('e2epost00001', 'e2etag000001')");

        foreach (string stmt in statements)
        {
            string payload = JsonSerializer.Serialize(new
            {
                requests = new object[]
                {
                    new { type = "execute", stmt = new { sql = stmt } },
                    new { type = "close" },
                },
            });

            using StringContent content = new(payload, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await http.PostAsync($"http://127.0.0.1:{sqldPort}/v2/pipeline", content);
            response.EnsureSuccessStatusCode();
        }
    }

    private static string? FindSystemChromium()
    {
        string? envPath = Environment.GetEnvironmentVariable("CHROME_PATH");
        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
        {
            return envPath;
        }

        string[] candidates = ["/usr/bin/chromium", "/usr/bin/chromium-browser", "/usr/bin/google-chrome-stable", "/usr/bin/google-chrome"];
        return candidates.FirstOrDefault(File.Exists);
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
        string payloadJson = JsonSerializer.Serialize(new { iss, sub = "e2e-user", email, exp, aud = new[] { aud } });

        string headerB64 = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(headerJson));
        string payloadB64 = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payloadJson));
        string signingInput = $"{headerB64}.{payloadB64}";

        byte[] sig = rsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{signingInput}.{Base64Url.EncodeToString(sig)}";
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "NickSpaghetti.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate NickSpaghetti.slnx.");
    }

    private static List<string> SplitSqlStatements(string sql)
    {
        List<string> statements = [];
        ReadOnlySpan<char> remaining = sql.AsSpan().TrimStart('\uFEFF');

        while (!remaining.IsEmpty)
        {
            int idx = remaining.IndexOf(';');
            ReadOnlySpan<char> segment = idx >= 0 ? remaining[..idx] : remaining;
            ReadOnlySpan<char> trimmed = segment.Trim();

            if (!trimmed.IsEmpty
                && !trimmed.Equals("BEGIN TRANSACTION", StringComparison.OrdinalIgnoreCase)
                && !trimmed.Equals("COMMIT", StringComparison.OrdinalIgnoreCase))
            {
                statements.Add(trimmed.ToString());
            }

            remaining = idx >= 0 ? remaining[(idx + 1)..] : ReadOnlySpan<char>.Empty;
        }

        return statements;
    }

    private static int GetFreeTcpPort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task WaitForHttpOkAsync(HttpClient http, string url, TimeSpan timeout)
    {
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            try
            {
                using HttpResponseMessage res = await http.GetAsync(url);
                if (res.StatusCode == HttpStatusCode.OK)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"Endpoint {url} did not return 200 OK within {timeout.TotalSeconds}s.");
    }

    private static async Task<int> GetMappedPortAsync(string containerName, int containerPort)
    {
        string output = await RunDockerAsync(["port", containerName, $"{containerPort}/tcp"]);
        string firstLine = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        int colonIndex = firstLine.LastIndexOf(':');
        return int.Parse(firstLine[(colonIndex + 1)..], CultureInfo.InvariantCulture);
    }

    private static async Task<string> RunDockerAsync(string[] args)
    {
        ProcessStartInfo psi = new("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (string arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using Process process = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start docker CLI.");

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        string stdout = await stdoutTask;
        string stderr = await stderrTask;

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"docker {string.Join(' ', args)} failed ({process.ExitCode}): {stderr}");
        }

        return stdout;
    }

    private static async Task TryRunDockerAsync(string[] args)
    {
        try
        {
            await RunDockerAsync(args);
        }
        catch (InvalidOperationException)
        {
        }
    }
}
