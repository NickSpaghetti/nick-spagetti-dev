using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Services;

public sealed partial class DevDatabaseInitializer(
    IMigrationDataAccess migrationDataAccess,
    IPostDataAccess postDataAccess,
    IProjectDataAccess projectDataAccess,
    IMediaStorageDataAccess mediaStorage,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<DevDatabaseInitializer> logger)
{
    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (mediaStorage.IsConfigured)
        {
            try
            {
                await mediaStorage.EnsureBucketReadyAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogMediaBucketInitFailed(logger, ex);
            }
        }

        long postsTableExists = await migrationDataAccess.SelectTableExistsAsync("posts", cancellationToken).ConfigureAwait(false);
        if (postsTableExists == 0)
        {
            string migrationsPath = configuration[ConfigurationKeys.MigrationsSqlPath] ?? "/src/migrations/migrations.sql";
            if (!File.Exists(migrationsPath))
            {
                LogMigrationsFileMissing(logger, migrationsPath);
                return;
            }

            string sql = await File.ReadAllTextAsync(migrationsPath, cancellationToken).ConfigureAwait(false);
            foreach (string statement in SplitSqlStatements(sql))
            {
                await migrationDataAccess.ExecuteRawSqlAsync(statement, cancellationToken).ConfigureAwait(false);
            }

            LogMigrationsApplied(logger, migrationsPath);
        }

        IReadOnlyList<Post> existingPosts = await postDataAccess.SelectPublishedAsync(cancellationToken).ConfigureAwait(false);
        if (existingPosts.Count == 0)
        {
            string now = timeProvider.GetUtcNow().ToString("O");
            await postDataAccess.InsertAsync(new Post
            {
                Id = NanoId.NewId(),
                Slug = "hello-beastcoast",
                Title = "Building nick-spagetti-dev on .NET 11 Native AOT",
                Summary = "First devlog entry verifying Aspire, sqld, EF Core migrations, and Dapper.AOT.",
                BodyMarkdown = "# Hello from BeastCoast\n\nRunning on .NET 11 Native AOT, HTMX 4.0.2, and Turso/libSQL.",
                Category = PostCategory.Devlog.ToSlug(),
                PublishedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                IsPublished = 1,
                IsDeleted = 0,
            }, cancellationToken).ConfigureAwait(false);

            LogSeededDevData(logger, "posts");
        }

        IReadOnlyList<Project> existingProjects = await projectDataAccess.SelectPublishedAsync(cancellationToken).ConfigureAwait(false);
        if (existingProjects.Count == 0)
        {
            string now = timeProvider.GetUtcNow().ToString("O");
            await projectDataAccess.InsertAsync(new Project
            {
                Id = NanoId.NewId(),
                Slug = "nick-spagetti-dev",
                Name = "nick-spagetti-dev",
                Tagline = "Personal portfolio and BeastCoast game devlog built with .NET 11 Native AOT and HTMX 4.",
                DescriptionMarkdown = "Server-rendered HTML with Razor Slices, HTMX 4.0.2, Dapper.AOT, and Turso.",
                RepoUrl = "https://github.com/NickSpaghetti/nick-spagetti-dev",
                Category = ProjectCategory.Software.ToSlug(),
                TechTagsJson = """["C# 15",".NET 11","Native AOT","HTMX 4","Turso"]""",
                FeaturedOrder = 1,
                CreatedAt = now,
                UpdatedAt = now,
                IsPublished = 1,
                IsDeleted = 0,
            }, cancellationToken).ConfigureAwait(false);

            LogSeededDevData(logger, "projects");
        }
    }

    private static List<string> SplitSqlStatements(string sql)
    {
        List<string> statements = [];
        ReadOnlySpan<char> remaining = sql.AsSpan().TrimStart('\uFEFF');

        while (!remaining.IsEmpty)
        {
            int semicolonIndex = remaining.IndexOf(';');
            ReadOnlySpan<char> segment = semicolonIndex >= 0
                ? remaining[..semicolonIndex]
                : remaining;

            ReadOnlySpan<char> trimmed = segment.Trim();
            if (!trimmed.IsEmpty
                && !trimmed.Equals("BEGIN TRANSACTION", StringComparison.OrdinalIgnoreCase)
                && !trimmed.Equals("COMMIT", StringComparison.OrdinalIgnoreCase))
            {
                statements.Add(trimmed.ToString());
            }

            remaining = semicolonIndex >= 0
                ? remaining[(semicolonIndex + 1)..]
                : ReadOnlySpan<char>.Empty;
        }

        return statements;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Migrations SQL file not found at {Path}")]
    private static partial void LogMigrationsFileMissing(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied database migrations from {Path}")]
    private static partial void LogMigrationsApplied(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded local development data for {Table}")]
    private static partial void LogSeededDevData(ILogger logger, string table);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to initialize local dev media bucket")]
    private static partial void LogMediaBucketInitFailed(ILogger logger, Exception exception);
}
