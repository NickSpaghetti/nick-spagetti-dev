#:property ManagePackageVersionsCentrally=false
#:property PublishAot=false
#:package Microsoft.Data.Sqlite@11.0.0

using System.Diagnostics;
using Microsoft.Data.Sqlite;

const string project = "src/NickSpaghetti.Migrations";
string versionsDir = Path.Combine(project, "sql", "versions");
string? baseRef = Environment.GetEnvironmentVariable("BASE_REF");

Console.WriteLine("[1/4] Checking for pending EF Core model changes...");
Run("dotnet", "tool restore", quiet: true);
Run("dotnet", $"ef migrations has-pending-model-changes --no-build --project {project}");

Console.WriteLine("[2/4] Verifying generated SQL and manifest.txt are in sync...");
Run("./scripts/generate-migrations.sh", string.Empty, quiet: true);

if (RunExitCode("git", $"diff --exit-code -- {project}/sql/") != 0)
{
    Console.Error.WriteLine($"ERROR: {project}/sql/ is out of sync with EF Core migrations. Run 'make migrate-script' and commit the result.");
    Run("git", $"diff --stat -- {project}/sql/");
    return 1;
}

string untracked = RunCapture("git", $"ls-files --others --exclude-standard -- {project}/sql/").Trim();
if (untracked.Length > 0)
{
    Console.Error.WriteLine("ERROR: Untracked migration SQL files detected. Run 'make migrate-script' and commit all generated files.");
    Console.Error.WriteLine(untracked);
    return 1;
}

Console.WriteLine("[3/4] Checking append-only migration history...");
string manifestPath = Path.Combine(versionsDir, "manifest.txt");
string[] headMigs = ReadLines(manifestPath);
if (!string.IsNullOrWhiteSpace(baseRef) && TryGitShow($"{baseRef}:{project}/sql/versions/manifest.txt", out string baseManifest))
{
    string[] baseMigs = baseManifest.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (headMigs.Length < baseMigs.Length)
    {
        Console.Error.WriteLine($"ERROR: Migrations were removed relative to {baseRef}.");
        return 1;
    }

    for (int i = 0; i < baseMigs.Length; i++)
    {
        if (!string.Equals(baseMigs[i], headMigs[i], StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"ERROR: Migration order diverged at index {i}: {baseRef} has '{baseMigs[i]}', PR has '{headMigs[i]}'. Migrations must be append-only.");
            return 1;
        }

        string relSql = $"{project}/sql/versions/{baseMigs[i]}.sql";
        if (!TryGitShow($"{baseRef}:{relSql}", out string baseSql) ||
            !string.Equals(NormalizeNewlines(baseSql), NormalizeNewlines(File.ReadAllText(relSql)), StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"ERROR: Historical migration '{baseMigs[i]}.sql' was modified after merging to {baseRef}. Create a new forward migration instead.");
            return 1;
        }
    }

    Console.WriteLine($"  Append-only check passed ({baseMigs.Length} base migrations intact, {headMigs.Length} total).");
}
else
{
    Console.WriteLine($"  No base manifest at '{(string.IsNullOrWhiteSpace(baseRef) ? "<none>" : baseRef)}'; skipping prefix diff.");
}

Console.WriteLine("[4/4] Verifying sequential apply and idempotency on clean SQLite...");
if (headMigs.Length == 0)
{
    Console.Error.WriteLine("ERROR: manifest.txt is empty.");
    return 1;
}

string[] sorted = [.. headMigs.OrderBy(static m => m, StringComparer.Ordinal)];
if (!headMigs.SequenceEqual(sorted, StringComparer.Ordinal))
{
    Console.Error.WriteLine("ERROR: manifest.txt is not strictly ordered by timestamp.");
    return 1;
}

if (headMigs.Length != headMigs.Distinct(StringComparer.Ordinal).Count())
{
    Console.Error.WriteLine("ERROR: Duplicate migration IDs in manifest.txt.");
    return 1;
}

using SqliteConnection conn = new("Data Source=:memory:");
conn.Open();
using (SqliteCommand initCmd = conn.CreateCommand())
{
    initCmd.CommandText = """
        CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
            "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
            "ProductVersion" TEXT NOT NULL
        );
        """;
    initCmd.ExecuteNonQuery();
}

for (int run = 1; run <= 2; run++)
{
    HashSet<string> applied = new(StringComparer.Ordinal);
    using (SqliteCommand q = conn.CreateCommand())
    {
        q.CommandText = "SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\";";
        using SqliteDataReader reader = q.ExecuteReader();
        while (reader.Read())
        {
            applied.Add(reader.GetString(0));
        }
    }

    int appliedNow = 0;
    foreach (string mig in headMigs)
    {
        string sqlFile = Path.Combine(versionsDir, $"{mig}.sql");
        if (!File.Exists(sqlFile))
        {
            Console.Error.WriteLine($"ERROR: Missing migration file {sqlFile}");
            return 1;
        }

        if (applied.Contains(mig))
        {
            continue;
        }

        using SqliteCommand exec = conn.CreateCommand();
        exec.CommandText = File.ReadAllText(sqlFile).TrimStart('\uFEFF');
        exec.ExecuteNonQuery();
        appliedNow++;
    }

    int expected = run == 1 ? headMigs.Length : 0;
    if (appliedNow != expected)
    {
        Console.Error.WriteLine($"ERROR: Run {run} applied {appliedNow} migrations, expected {expected}.");
        return 1;
    }
}

Console.WriteLine($"  Sequential apply + idempotency passed ({headMigs.Length} migrations).");
return 0;

static string[] ReadLines(string path) =>
    File.ReadAllLines(path)
        .Select(static l => l.Trim())
        .Where(static l => l.Length > 0)
        .ToArray();

static string NormalizeNewlines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

static void Run(string file, string args, bool quiet = false)
{
    int code = RunExitCode(file, args, quiet);
    if (code != 0)
    {
        Environment.Exit(code);
    }
}

static int RunExitCode(string file, string args, bool quiet = false)
{
    ProcessStartInfo psi = new(file, args)
    {
        RedirectStandardOutput = quiet,
        RedirectStandardError = quiet,
    };
    using Process proc = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {file}");
    proc.WaitForExit();
    return proc.ExitCode;
}

static string RunCapture(string file, string args)
{
    ProcessStartInfo psi = new(file, args)
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    using Process proc = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {file}");
    string stdout = proc.StandardOutput.ReadToEnd();
    proc.WaitForExit();
    return stdout;
}

static bool TryGitShow(string spec, out string content)
{
    ProcessStartInfo psi = new("git", $"show {spec}")
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    using Process proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start git");
    content = proc.StandardOutput.ReadToEnd();
    proc.WaitForExit();
    return proc.ExitCode == 0;
}
