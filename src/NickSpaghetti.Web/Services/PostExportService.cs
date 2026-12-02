using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public sealed partial class PostExportService(
    IPostDataAccess postDataAccess,
    IProjectDataAccess projectDataAccess,
    ITagDataAccess tagDataAccess,
    TimeProvider timeProvider,
    ILogger<PostExportService> logger) : IPostExportService
{
    public const string BackupSchema = BackupFormat.Schema;
    public const int CurrentFormatVersion = BackupFormat.CurrentFormatVersion;

    public async ValueTask<ExportResult> ExportPostsZipAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Task<IReadOnlyList<Post>> postsTask = postDataAccess.SelectAllAsync(cancellationToken).AsTask();
            Task<IReadOnlyList<Project>> projectsTask = projectDataAccess.SelectAllForExportAsync(cancellationToken).AsTask();
            Task<IReadOnlyList<Tag>> tagsTask = tagDataAccess.SelectAllAsync(cancellationToken).AsTask();
            Task<IReadOnlyList<PostTagMapping>> mappingsTask = tagDataAccess.SelectAllPostTagMappingsAsync(cancellationToken).AsTask();

            await Task.WhenAll(postsTask, projectsTask, tagsTask, mappingsTask).ConfigureAwait(false);

            IReadOnlyList<Post> posts = await postsTask.ConfigureAwait(false);
            IReadOnlyList<Project> projects = await projectsTask.ConfigureAwait(false);
            IReadOnlyList<Tag> tags = await tagsTask.ConfigureAwait(false);
            IReadOnlyList<PostTagMapping> allMappings = await mappingsTask.ConfigureAwait(false);

            Dictionary<string, List<string>> tagsByPost = new(StringComparer.Ordinal);
            foreach (PostTagMapping mapping in allMappings)
            {
                if (!tagsByPost.TryGetValue(mapping.PostId, out List<string>? list))
                {
                    list = [];
                    tagsByPost[mapping.PostId] = list;
                }

                list.Add(mapping.TagName);
            }

            DateTimeOffset exportedAtUtc = timeProvider.GetUtcNow();
            string exportedAtIso = exportedAtUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

            MemoryStream ms = new();
            try
            {
                using (ZipArchive archive = new(ms, ZipArchiveMode.Create, leaveOpen: true))
                {
                    BackupManifest manifest = new(
                        BackupFormat.Schema,
                        BackupFormat.CurrentFormatVersion,
                        exportedAtIso,
                        new BackupManifestCounts(posts.Count, projects.Count, tags.Count));

                    ZipArchiveEntry manifestEntry = archive.CreateEntry(BackupFormat.ManifestEntry, CompressionLevel.Optimal);
                    await using (Stream manifestStream = manifestEntry.Open())
                    {
                        await JsonSerializer.SerializeAsync(
                            manifestStream,
                            manifest,
                            BackupJsonContext.Default.BackupManifest,
                            cancellationToken).ConfigureAwait(false);
                    }

                    foreach (Post post in posts)
                    {
                        IReadOnlyList<string> tagNames = tagsByPost.TryGetValue(post.Id, out List<string>? found) ? found : [];
                        string folder = (post.IsPublished == 1 ? BackupArchiveFolder.Published : BackupArchiveFolder.Drafts).ToFolderName();
                        string entryPath = $"{BackupFormat.PostsRoot}/{folder}/{post.Slug}.md";

                        ZipArchiveEntry entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
                        await using Stream entryStream = entry.Open();
                        await using StreamWriter writer = new(entryStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                        await writer.WriteAsync(BuildPostMarkdown(post, tagNames)).ConfigureAwait(false);
                    }

                    foreach (Project project in projects)
                    {
                        string folder = (project.IsPublished == 1 ? BackupArchiveFolder.Published : BackupArchiveFolder.Drafts).ToFolderName();
                        string entryPath = $"{BackupFormat.ProjectsRoot}/{folder}/{project.Slug}.md";

                        ZipArchiveEntry entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
                        await using Stream entryStream = entry.Open();
                        await using StreamWriter writer = new(entryStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                        await writer.WriteAsync(BuildProjectMarkdown(project)).ConfigureAwait(false);
                    }

                    List<BackupTagEntry> tagEntries = new(tags.Count);
                    foreach (Tag tag in tags)
                    {
                        tagEntries.Add(new BackupTagEntry(tag.Id, tag.Name, tag.Slug, tag.CreatedAt, tag.UpdatedAt));
                    }

                    ZipArchiveEntry tagsEntry = archive.CreateEntry(BackupFormat.TagsEntry, CompressionLevel.Optimal);
                    await using (Stream tagsStream = tagsEntry.Open())
                    {
                        await JsonSerializer.SerializeAsync(
                            tagsStream,
                            tagEntries,
                            BackupJsonContext.Default.ListBackupTagEntry,
                            cancellationToken).ConfigureAwait(false);
                    }
                }

                ms.Position = 0;
                string timestamp = exportedAtUtc.ToString("yyyy-MM-ddTHH-mm-ssZ", CultureInfo.InvariantCulture);
                return new ExportResult(new ExportedZip(ms, $"nick-spaghetti-backup-{timestamp}.zip"));
            }
            catch
            {
                await ms.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogExportFailed(logger, ex);
            return new PostDependencyException(new FailedPostStorageException(ex));
        }
    }

    private static string BuildPostMarkdown(Post post, IReadOnlyList<string> tagNames)
    {
        string body = post.BodyMarkdown ?? string.Empty;
        StringBuilder sb = new(body.Length + 256);
        sb.AppendLine("---");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Id}: {QuoteYaml(post.Id)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Slug}: {QuoteYaml(post.Slug)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Title}: {QuoteYaml(post.Title)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Summary}: {QuoteYaml(post.Summary)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Category}: {QuoteYaml(post.Category)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Status}: {(post.IsPublished == 1 ? PostStatusFilter.Published : PostStatusFilter.Draft).ToQueryValue()}");

        if (!string.IsNullOrWhiteSpace(post.CoverImageUrl))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.CoverImageUrl}: {QuoteYaml(post.CoverImageUrl)}");
        }

        if (!string.IsNullOrWhiteSpace(post.PublishedAt))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.PublishedAt}: {QuoteYaml(post.PublishedAt)}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.CreatedAt}: {QuoteYaml(post.CreatedAt)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.UpdatedAt}: {QuoteYaml(post.UpdatedAt)}");

        if (tagNames.Count > 0)
        {
            sb.Append(BackupFormat.Frontmatter.Tags).Append(": [");
            for (int i = 0; i < tagNames.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }

                sb.Append(QuoteYaml(tagNames[i]));
            }

            sb.AppendLine("]");
        }

        sb.AppendLine("---");
        sb.AppendLine();
        sb.Append(body);
        if (!body.EndsWith('\n'))
        {
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static string BuildProjectMarkdown(Project project)
    {
        string description = project.DescriptionMarkdown ?? string.Empty;
        StringBuilder sb = new(description.Length + 256);
        sb.AppendLine("---");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Id}: {QuoteYaml(project.Id)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Slug}: {QuoteYaml(project.Slug)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Name}: {QuoteYaml(project.Name)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Tagline}: {QuoteYaml(project.Tagline)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Category}: {QuoteYaml(project.Category)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.FeaturedOrder}: {project.FeaturedOrder}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.Status}: {(project.IsPublished == 1 ? PostStatusFilter.Published : PostStatusFilter.Draft).ToQueryValue()}");

        if (!string.IsNullOrWhiteSpace(project.RepoUrl))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.RepoUrl}: {QuoteYaml(project.RepoUrl)}");
        }

        if (!string.IsNullOrWhiteSpace(project.LiveUrl))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.LiveUrl}: {QuoteYaml(project.LiveUrl)}");
        }

        if (!string.IsNullOrWhiteSpace(project.CoverImageUrl))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.CoverImageUrl}: {QuoteYaml(project.CoverImageUrl)}");
        }

        if (!string.IsNullOrWhiteSpace(project.TechTagsJson))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.TechTagsJson}: {QuoteYaml(project.TechTagsJson)}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.CreatedAt}: {QuoteYaml(project.CreatedAt)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{BackupFormat.Frontmatter.UpdatedAt}: {QuoteYaml(project.UpdatedAt)}");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.Append(description);
        if (!description.EndsWith('\n'))
        {
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static string QuoteYaml(string value)
    {
        string escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to build full backup export zip archive")]
    private static partial void LogExportFailed(ILogger logger, Exception exception);
}
