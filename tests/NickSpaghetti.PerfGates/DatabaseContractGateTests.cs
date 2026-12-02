using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace NickSpaghetti.PerfGates;

public sealed class DatabaseContractGateTests(ITestOutputHelper output)
{
    [Fact]
    public async Task SqldSchema_SatisfiesDataContractsIndexesAndZeroFullTableScans()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string suffix = Guid.NewGuid().ToString("N")[..8];
        string sqldName = $"db-gate-sqld-{suffix}";

        try
        {
            await RunDockerAsync(
            [
                "run", "-d", "--rm",
                "--name", sqldName,
                "-e", "SQLD_NODE=primary",
                "-p", "127.0.0.1::8080",
                "ghcr.io/tursodatabase/libsql-server:latest",
            ], ct);

            int sqldPort = await GetMappedPortAsync(sqldName, 8080, ct);
            using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
            await WaitForHealthAsync(http, sqldPort, ct);

            // Apply real EF Core generated migrations.sql
            string repoRoot = FindRepoRoot();
            string migrationsSql = await File.ReadAllTextAsync(
                Path.Combine(repoRoot, "src", "NickSpaghetti.Migrations", "sql", "migrations.sql"), ct);

            foreach (string stmt in SplitSqlStatements(migrationsSql))
            {
                await ExecuteSqlAsync(http, sqldPort, stmt, ct);
            }

            // 1. Data contract: every content table has audit & soft-delete columns + is_deleted index
            string[] contentTables = ["posts", "projects", "tags"];
            string[] requiredAuditCols = ["id", "created_at", "updated_at", "is_deleted", "deleted_at"];

            foreach (string table in contentTables)
            {
                List<string> columns = await QueryColumnValuesAsync(http, sqldPort, $"PRAGMA table_info('{table}')", 1, ct);
                foreach (string requiredCol in requiredAuditCols)
                {
                    Assert.Contains(requiredCol, columns);
                }

                List<string> indexes = await QueryColumnValuesAsync(http, sqldPort, $"PRAGMA index_list('{table}')", 1, ct);
                Assert.Contains(indexes, idx => idx.Contains("is_deleted", StringComparison.OrdinalIgnoreCase));
                Assert.Contains(indexes, idx => idx.Contains("slug", StringComparison.OrdinalIgnoreCase));
                output.WriteLine($"[DB Contract] {table}: {columns.Count} cols, {indexes.Count} indexes OK");
            }

            // 2. Constraint contract: UNIQUE slug enforced at DB layer
            await ExecuteSqlAsync(
                http,
                sqldPort,
                """
                INSERT INTO posts (id, slug, title, summary, body_markdown, category, published_at, created_at, updated_at, is_published, is_deleted)
                VALUES ('dbtest000001', 'unique-slug', 'Title', 'Summary', '# Body', 'devlog', '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', 1, 0)
                """,
                ct);

            string duplicateResult = await ExecuteSqlRawStatusAsync(
                http,
                sqldPort,
                """
                INSERT INTO posts (id, slug, title, summary, body_markdown, category, published_at, created_at, updated_at, is_published, is_deleted)
                VALUES ('dbtest000002', 'unique-slug', 'Dup', 'Summary', '# Body', 'devlog', '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', 1, 0)
                """,
                ct);
            Assert.Equal("error", duplicateResult);

            // 3. Query-plan performance gate: zero full table SCANs and zero TEMP B-TREE sorts on production queries
            (string Name, string Sql)[] indexedQueries =
            [
                ("posts_published", "SELECT id, slug FROM posts WHERE is_deleted = 0 AND is_published = 1 ORDER BY published_at DESC LIMIT 10 OFFSET 0"),
                ("posts_by_category", "SELECT id, slug FROM posts WHERE is_deleted = 0 AND is_published = 1 AND category = 'devlog' ORDER BY published_at DESC LIMIT 10 OFFSET 0"),
                ("posts_by_slug", "SELECT id, slug FROM posts WHERE is_deleted = 0 AND slug = 'unique-slug' LIMIT 1"),
                ("posts_admin_all", "SELECT id, slug FROM posts WHERE is_deleted = 0 ORDER BY updated_at DESC LIMIT 10 OFFSET 0"),
                ("posts_admin_drafts", "SELECT id, slug FROM posts WHERE is_deleted = 0 AND is_published = 0 ORDER BY updated_at DESC LIMIT 10 OFFSET 0"),
                ("projects_published", "SELECT id, slug FROM projects WHERE is_deleted = 0 AND is_published = 1 ORDER BY featured_order ASC, name ASC LIMIT 10 OFFSET 0"),
                ("projects_by_category", "SELECT id, slug FROM projects WHERE is_deleted = 0 AND is_published = 1 AND category = 'software' ORDER BY featured_order ASC, name ASC LIMIT 10 OFFSET 0"),
            ];

            foreach ((string name, string sql) in indexedQueries)
            {
                List<string> planLines = await QueryColumnValuesAsync(http, sqldPort, $"EXPLAIN QUERY PLAN {sql}", 3, ct);
                string plan = string.Join(" | ", planLines);
                output.WriteLine($"[EXPLAIN] {name}: {plan}");

                Assert.DoesNotContain("SCAN ", plan, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("USE TEMP B-TREE", plan, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("USING INDEX", plan, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            await TryRunDockerAsync(["rm", "-f", sqldName]);
        }
    }

    private static async Task ExecuteSqlAsync(HttpClient http, int port, string sql, CancellationToken ct)
    {
        string status = await ExecuteSqlRawStatusAsync(http, port, sql, ct);
        Assert.Equal("ok", status);
    }

    private static async Task<string> ExecuteSqlRawStatusAsync(HttpClient http, int port, string sql, CancellationToken ct)
    {
        using JsonDocument doc = await PostPipelineAsync(http, port, sql, ct);
        return doc.RootElement.GetProperty("results")[0].GetProperty("type").GetString() ?? "error";
    }

    private static async Task<List<string>> QueryColumnValuesAsync(HttpClient http, int port, string sql, int colIndex, CancellationToken ct)
    {
        using JsonDocument doc = await PostPipelineAsync(http, port, sql, ct);
        JsonElement result = doc.RootElement.GetProperty("results")[0].GetProperty("response").GetProperty("result");
        List<string> values = [];
        foreach (JsonElement row in result.GetProperty("rows").EnumerateArray())
        {
            JsonElement cell = row[colIndex];
            if (cell.TryGetProperty("value", out JsonElement val) && val.ValueKind == JsonValueKind.String)
            {
                values.Add(val.GetString()!);
            }
        }

        return values;
    }

    private static async Task<JsonDocument> PostPipelineAsync(HttpClient http, int port, string sql, CancellationToken ct)
    {
        string payload = JsonSerializer.Serialize(new
        {
            requests = new object[]
            {
                new { type = "execute", stmt = new { sql } },
                new { type = "close" },
            },
        });

        using StringContent content = new(payload, Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await http.PostAsync($"http://127.0.0.1:{port}/v2/pipeline", content, ct);
        response.EnsureSuccessStatusCode();
        string body = await response.Content.ReadAsStringAsync(ct);
        return JsonDocument.Parse(body);
    }

    private static async Task WaitForHealthAsync(HttpClient http, int port, CancellationToken ct)
    {
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(20))
        {
            try
            {
                using HttpResponseMessage res = await http.GetAsync($"http://127.0.0.1:{port}/health", ct);
                if (res.StatusCode == HttpStatusCode.OK)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }

            await Task.Delay(50, ct);
        }

        throw new TimeoutException("sqld did not become healthy.");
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

    private static async Task<int> GetMappedPortAsync(string containerName, int containerPort, CancellationToken ct)
    {
        string output = await RunDockerAsync(["port", containerName, $"{containerPort}/tcp"], ct);
        string firstLine = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        int colonIndex = firstLine.LastIndexOf(':');
        return int.Parse(firstLine[(colonIndex + 1)..], CultureInfo.InvariantCulture);
    }

    private static async Task<string> RunDockerAsync(string[] args, CancellationToken ct)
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

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        Task<string> stderrTask = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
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
            await RunDockerAsync(args, CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
        }
    }
}
