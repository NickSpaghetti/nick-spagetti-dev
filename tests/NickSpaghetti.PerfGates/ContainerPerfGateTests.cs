using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Xunit;

namespace NickSpaghetti.PerfGates;

public sealed class ContainerPerfGateTests(ITestOutputHelper output)
{
    // Hard gates from docs/Performance.md (Azure Consumption 0.25 vCPU / 512 MiB tier)
    private const double MaxImageSizeMb = 75.0;
    private const double MaxColdStartMs = 750.0;    // Includes DataProtection key init under 0.25 vCPU + Pi 5 headroom
    private const double MaxIdleCpuPercent = 0.5;   // 0.005 vCPU (50% of Azure 0.01 active trigger)
    private const double MaxPeakMemoryMiB = 128.0;  // 25% of 512 MiB container ceiling
    private const double MaxLoadCpuPercent = 12.5;  // 0.125 vCPU (50% of 0.25 vCPU ceiling)
    private const double MaxP95LatencyMs = 100.0;   // 1 Linux CFS period (100ms) under 0.25 vCPU quota

    private static string ImageName =>
        Environment.GetEnvironmentVariable("PERF_IMAGE") ?? "ghcr.io/nickspaghetti/nick-spagetti-dev:local";

    [Fact]
    public async Task ProdNativeAotContainer_StaysWithinAzureFreeTierGates()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string suffix = Guid.NewGuid().ToString("N")[..8];
        string networkName = $"perf-net-{suffix}";
        string sqldName = $"perf-sqld-{suffix}";
        string webName = $"perf-web-{suffix}";

        // 1. Prod image size gate
        string sizeBytesRaw = await RunDockerAsync(["image", "inspect", ImageName, "--format", "{{.Size}}"], ct);
        double imageSizeMb = double.Parse(sizeBytesRaw.Trim(), CultureInfo.InvariantCulture) / (1024.0 * 1024.0);
        output.WriteLine($"Prod image size : {imageSizeMb:F1} MB (gate <= {MaxImageSizeMb} MB)");
        Assert.True(imageSizeMb <= MaxImageSizeMb, $"Prod image {imageSizeMb:F1} MB exceeds {MaxImageSizeMb} MB gate.");

        try
        {
            await RunDockerAsync(["network", "create", networkName], ct);

            // 2. Start ephemeral sqld (no persistent volume pollution)
            await RunDockerAsync(
            [
                "run", "-d", "--rm",
                "--name", sqldName,
                "--network", networkName,
                "-e", "SQLD_NODE=primary",
                "-p", "127.0.0.1::8080",
                "ghcr.io/tursodatabase/libsql-server:latest",
            ], ct);

            int sqldHostPort = await GetMappedPortAsync(sqldName, 8080, ct);
            using HttpClient httpClient = new() { Timeout = TimeSpan.FromSeconds(5) };
            await WaitForHttpOkAsync(httpClient, $"http://127.0.0.1:{sqldHostPort}/health", TimeSpan.FromSeconds(20), ct);
            await SeedSqldAsync(httpClient, sqldHostPort, ct);

            int webHostPort = GetFreeTcpPort();
            string baseUrl = $"http://127.0.0.1:{webHostPort}";

            // 3. Create container with pre-allocated host port so we don't pay `docker port`
            // CLI overhead during cold-start measurement under exact Azure limits (0.25 vCPU / 512 MiB).
            await RunDockerAsync(
            [
                "create", "--rm",
                "--name", webName,
                "--network", networkName,
                "--cpus=0.25",
                "--memory=512m",
                "--memory-swap=512m",
                "-e", "ASPNETCORE_ENVIRONMENT=Production",
                "-e", $"TURSO_DATABASE_URL=http://{sqldName}:8080",
                "-p", $"127.0.0.1:{webHostPort}:8080",
                ImageName,
            ], ct);

            await RunDockerAsync(["start", webName], ct);
            await WaitForHttpOkAsync(httpClient, $"{baseUrl}/healthz", TimeSpan.FromSeconds(10), ct);
            DateTimeOffset readyAt = DateTimeOffset.UtcNow;

            string startedAtRaw = (await RunDockerAsync(["inspect", webName, "--format", "{{.State.StartedAt}}"], ct)).Trim();
            DateTimeOffset startedAt = DateTimeOffset.Parse(startedAtRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            double coldStartMs = Math.Max(0, (readyAt - startedAt).TotalMilliseconds);
            output.WriteLine($"Cold start      : {coldStartMs:F1} ms (gate <= {MaxColdStartMs} ms)");

            // 4. Settle and measure idle CPU + idle RAM
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            ContainerStats idleStats = await SampleStatsAsync(webName, ct);
            output.WriteLine($"Idle CPU        : {idleStats.CpuPercent:F2}% (gate <= {MaxIdleCpuPercent}%)");
            output.WriteLine($"Idle RAM (RSS)  : {idleStats.MemoryMiB:F1} MiB");

            // 5. Warm up HTTP/DB connection pool (1 request per route), then run burst load
            // across real application routes (excluding /healthz from latency dilution).
            string[] routes = ["/", "/devlogs", "/rss.xml", "/api/posts", "/api/projects"];
            foreach (string route in routes)
            {
                using HttpResponseMessage warmup = await httpClient.GetAsync($"{baseUrl}{route}", ct);
                Assert.Equal(HttpStatusCode.OK, warmup.StatusCode);
            }

            Dictionary<string, List<double>> routeLatencies = routes.ToDictionary(static r => r, static _ => new List<double>(), StringComparer.Ordinal);
            List<double> latenciesMs = [];
            object latencyLock = new();
            List<ContainerStats> loadSamples = [];

            using CancellationTokenSource samplerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Task samplerTask = Task.Run(async () =>
            {
                while (!samplerCts.IsCancellationRequested)
                {
                    try
                    {
                        ContainerStats sample = await SampleStatsAsync(webName, samplerCts.Token);
                        loadSamples.Add(sample);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }, samplerCts.Token);

            const int totalRequests = 200;
            const int concurrency = 4;
            using SemaphoreSlim gate = new(concurrency);
            Task[] tasks = new Task[totalRequests];

            int containerPid = await GetContainerPidAsync(webName, ct);
            long? cpuStartUsec = TryReadCgroupCpuUsec(containerPid);
            Stopwatch burstWall = Stopwatch.StartNew();

            for (int i = 0; i < totalRequests; i++)
            {
                string route = routes[i % routes.Length];
                string url = $"{baseUrl}{route}";
                tasks[i] = Task.Run(async () =>
                {
                    await gate.WaitAsync(ct);
                    try
                    {
                        Stopwatch sw = Stopwatch.StartNew();
                        using HttpResponseMessage response = await httpClient.GetAsync(url, ct);
                        _ = await response.Content.ReadAsByteArrayAsync(ct);
                        sw.Stop();
                        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

                        double elapsed = sw.Elapsed.TotalMilliseconds;
                        lock (latencyLock)
                        {
                            latenciesMs.Add(elapsed);
                            routeLatencies[route].Add(elapsed);
                        }
                    }
                    finally
                    {
                        gate.Release();
                    }
                }, ct);
            }

            await Task.WhenAll(tasks);
            burstWall.Stop();
            long? cpuEndUsec = TryReadCgroupCpuUsec(containerPid);
            double? vmHwmMiB = TryReadVmHwmMiB(containerPid);

            await samplerCts.CancelAsync();
            await samplerTask;

            ContainerStats postLoadStats = await SampleStatsAsync(webName, ct);
            loadSamples.Add(postLoadStats);

            latenciesMs.Sort();
            double p95Ms = latenciesMs[(int)Math.Ceiling(latenciesMs.Count * 0.95) - 1];
            double cgroupPeakMemMiB = Math.Max(idleStats.MemoryMiB, loadSamples.Max(s => s.MemoryMiB));
            double peakRssMiB = vmHwmMiB ?? cgroupPeakMemMiB;
            double avgLoadCpuPercent = loadSamples.Average(s => s.CpuPercent);
            double? burstCgroupVcpu = (cpuStartUsec.HasValue && cpuEndUsec.HasValue && burstWall.Elapsed.TotalSeconds > 0)
                ? (cpuEndUsec.Value - cpuStartUsec.Value) / 1_000_000.0 / burstWall.Elapsed.TotalSeconds
                : null;

            output.WriteLine($"Peak RSS (VmHWM): {peakRssMiB:F1} MiB (gate <= {MaxPeakMemoryMiB} MiB)");
            output.WriteLine($"Cgroup Peak Mem : {cgroupPeakMemMiB:F1} MiB");
            output.WriteLine($"Burst Cgroup CPU: {(burstCgroupVcpu.HasValue ? $"{burstCgroupVcpu.Value:F4} vCPU ({burstWall.Elapsed.TotalMilliseconds:F0} ms window)" : "n/a")}");
            output.WriteLine($"Avg Load CPU    : {avgLoadCpuPercent:F2}% (gate <= {MaxLoadCpuPercent}%)");
            output.WriteLine($"Burst p95 (all) : {p95Ms:F1} ms (gate <= {MaxP95LatencyMs} ms)");
            foreach (string route in routes)
            {
                List<double> rList = routeLatencies[route];
                rList.Sort();
                double routeP95 = rList[(int)Math.Ceiling(rList.Count * 0.95) - 1];
                output.WriteLine($"  Route {route,-14} p95: {routeP95:F1} ms");
            }

            Assert.True(coldStartMs <= MaxColdStartMs, $"Cold start {coldStartMs:F1} ms exceeded {MaxColdStartMs} ms gate.");
            Assert.True(idleStats.CpuPercent <= MaxIdleCpuPercent, $"Idle CPU {idleStats.CpuPercent:F2}% exceeded {MaxIdleCpuPercent}% gate.");
            Assert.True(peakRssMiB <= MaxPeakMemoryMiB, $"Peak RSS {peakRssMiB:F1} MiB exceeded {MaxPeakMemoryMiB} MiB gate.");
            Assert.True(avgLoadCpuPercent <= MaxLoadCpuPercent, $"Avg Load CPU {avgLoadCpuPercent:F2}% exceeded {MaxLoadCpuPercent}% gate.");
            Assert.True(p95Ms <= MaxP95LatencyMs, $"Burst p95 latency {p95Ms:F1} ms exceeded {MaxP95LatencyMs} ms gate.");
        }
        finally
        {
            await TryRunDockerAsync(["rm", "-f", webName]);
            await TryRunDockerAsync(["rm", "-f", sqldName]);
            await TryRunDockerAsync(["network", "rm", networkName]);
        }
    }

    private static async Task SeedSqldAsync(HttpClient httpClient, int sqldHostPort, CancellationToken ct)
    {
        string repoRoot = FindRepoRoot();
        string migrationsPath = Path.Combine(repoRoot, "src", "NickSpaghetti.Migrations", "sql", "migrations.sql");
        string migrationSql = await File.ReadAllTextAsync(migrationsPath, ct);

        List<string> statements = SplitSqlStatements(migrationSql);
        // Seed a realistic populated catalog (60 posts with ~8 KB Markdown bodies each + 10 projects)
        string largeBody = string.Concat(Enumerable.Repeat("# Heading\n\nLorem ipsum dolor sit amet, consectetur adipiscing elit. ", 120));
        string escapedBody = largeBody.Replace("'", "''", StringComparison.Ordinal);
        for (int i = 1; i <= 60; i++)
        {
            string id = $"perfpost{i:D4}";
            string slug = $"perf-post-{i:D3}";
            string ts = $"2026-11-{(i % 28) + 1:D2}T12:00:00Z";
            statements.Add($"""
                INSERT INTO posts (id, slug, title, summary, body_markdown, category, published_at, created_at, updated_at, is_published, is_deleted)
                VALUES ('{id}', '{slug}', 'Perf Test Post {i}', 'Summary for post {i}', '{escapedBody}', 'devlog', '{ts}', '{ts}', '{ts}', 1, 0)
                """);
        }

        for (int i = 1; i <= 10; i++)
        {
            string id = $"perfproj{i:D4}";
            statements.Add($"""
                INSERT INTO projects (id, slug, name, tagline, description_markdown, repo_url, category, tech_tags_json, featured_order, created_at, updated_at, is_published, is_deleted)
                VALUES ('{id}', 'perf-proj-{i:D2}', 'Perf Project {i}', 'Tagline {i}', '{escapedBody}', 'https://github.com/NickSpaghetti/nick-spagetti-dev', 'software', '["C# 15"]', {i}, '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', 1, 0)
                """);
        }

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
            using HttpResponseMessage response = await httpClient.PostAsync($"http://127.0.0.1:{sqldHostPort}/v2/pipeline", content, ct);
            response.EnsureSuccessStatusCode();
        }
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

        throw new InvalidOperationException("Could not locate NickSpaghetti.slnx from test output directory.");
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

    private static async Task WaitForHttpOkAsync(HttpClient httpClient, string url, TimeSpan timeout, CancellationToken ct)
    {
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            try
            {
                using HttpResponseMessage response = await httpClient.GetAsync(url, ct);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // Container is still booting.
            }

            await Task.Delay(25, ct);
        }

        throw new TimeoutException($"Endpoint {url} did not return 200 OK within {timeout.TotalSeconds}s.");
    }

    private static int GetFreeTcpPort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task<int> GetMappedPortAsync(string containerName, int containerPort, CancellationToken ct)
    {
        string output = await RunDockerAsync(["port", containerName, $"{containerPort}/tcp"], ct);
        string firstLine = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        int colonIndex = firstLine.LastIndexOf(':');
        return int.Parse(firstLine[(colonIndex + 1)..], CultureInfo.InvariantCulture);
    }

    private static async Task<int> GetContainerPidAsync(string containerName, CancellationToken ct)
    {
        string pidText = await RunDockerAsync(["inspect", "--format", "{{.State.Pid}}", containerName], ct);
        return int.TryParse(pidText.Trim(), CultureInfo.InvariantCulture, out int pid) ? pid : 0;
    }

    private static double? TryReadVmHwmMiB(int pid)
    {
        if (pid <= 0)
        {
            return null;
        }

        try
        {
            string statusPath = $"/proc/{pid}/status";
            if (!File.Exists(statusPath))
            {
                return null;
            }

            foreach (string line in File.ReadLines(statusPath))
            {
                if (line.StartsWith("VmHWM:", StringComparison.Ordinal))
                {
                    string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && long.TryParse(parts[1], CultureInfo.InvariantCulture, out long kb))
                    {
                        return kb / 1024.0;
                    }
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return null;
    }

    private static long? TryReadCgroupCpuUsec(int pid)
    {
        if (pid <= 0)
        {
            return null;
        }

        try
        {
            string cgroupPath = $"/proc/{pid}/cgroup";
            if (!File.Exists(cgroupPath))
            {
                return null;
            }

            string? lastLine = File.ReadLines(cgroupPath).LastOrDefault();
            if (string.IsNullOrWhiteSpace(lastLine))
            {
                return null;
            }

            int lastColon = lastLine.LastIndexOf(':');
            if (lastColon < 0)
            {
                return null;
            }

            string relPath = lastLine[(lastColon + 1)..].TrimStart('/');
            string cpuStatPath = Path.Combine("/sys/fs/cgroup", relPath, "cpu.stat");
            if (!File.Exists(cpuStatPath))
            {
                return null;
            }

            foreach (string line in File.ReadLines(cpuStatPath))
            {
                if (line.StartsWith("usage_usec ", StringComparison.Ordinal))
                {
                    string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && long.TryParse(parts[1], CultureInfo.InvariantCulture, out long usec))
                    {
                        return usec;
                    }
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return null;
    }

    private static async Task<ContainerStats> SampleStatsAsync(string containerName, CancellationToken ct)
    {
        string line = await RunDockerAsync(
            ["stats", "--no-stream", "--format", "{{.CPUPerc}}|{{.MemUsage}}", containerName], ct);

        string[] parts = line.Trim().Split('|');
        double cpuPercent = double.Parse(parts[0].TrimEnd('%'), CultureInfo.InvariantCulture);
        string memUsedPart = parts[1].Split('/')[0].Trim();
        double memMiB = ParseMemoryMiB(memUsedPart);

        return new ContainerStats(cpuPercent, memMiB);
    }

    private static double ParseMemoryMiB(string text)
    {
        ReadOnlySpan<char> span = text.AsSpan().Trim();
        if (span.EndsWith("GiB", StringComparison.OrdinalIgnoreCase))
        {
            return double.Parse(span[..^3], CultureInfo.InvariantCulture) * 1024.0;
        }

        if (span.EndsWith("MiB", StringComparison.OrdinalIgnoreCase))
        {
            return double.Parse(span[..^3], CultureInfo.InvariantCulture);
        }

        if (span.EndsWith("KiB", StringComparison.OrdinalIgnoreCase))
        {
            return double.Parse(span[..^3], CultureInfo.InvariantCulture) / 1024.0;
        }

        if (span.EndsWith("B", StringComparison.OrdinalIgnoreCase))
        {
            return double.Parse(span[..^1], CultureInfo.InvariantCulture) / (1024.0 * 1024.0);
        }

        throw new FormatException($"Unexpected docker stats memory format: {text}");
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
            // Best-effort cleanup.
        }
    }

    private sealed record ContainerStats(double CpuPercent, double MemoryMiB);
}
