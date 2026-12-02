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
    public const string BackupSchema = "nickspaghetti.backup";
    public const int CurrentFormatVersion = 1;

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
                    ZipArchiveEntry manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                    await using (Stream manifestStream = manifestEntry.Open())
                    await using (Utf8JsonWriter manifestWriter = new(manifestStream, new JsonWriterOptions { Indented = true }))
                    {
                        manifestWriter.WriteStartObject();
                        manifestWriter.WriteString("schema", BackupSchema);
                        manifestWriter.WriteNumber("formatVersion", CurrentFormatVersion);
                        manifestWriter.WriteString("exportedAt", exportedAtIso);
                        manifestWriter.WriteStartObject("counts");
                        manifestWriter.WriteNumber("posts", posts.Count);
                        manifestWriter.WriteNumber("projects", projects.Count);
                        manifestWriter.WriteNumber("tags", tags.Count);
                        manifestWriter.WriteEndObject();
                        manifestWriter.WriteEndObject();
                        await manifestWriter.FlushAsync(cancellationToken).ConfigureAwait(false);
                    }

                    foreach (Post post in posts)
                    {
                        IReadOnlyList<string> tagNames = tagsByPost.TryGetValue(post.Id, out List<string>? found) ? found : [];
                        string folder = (post.IsPublished == 1 ? BackupArchiveFolder.Published : BackupArchiveFolder.Drafts).ToFolderName();
                        string entryPath = $"posts/{folder}/{post.Slug}.md";

                        ZipArchiveEntry entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
                        await using Stream entryStream = entry.Open();
                        await using StreamWriter writer = new(entryStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                        await writer.WriteAsync(BuildPostMarkdown(post, tagNames)).ConfigureAwait(false);
                    }

                    foreach (Project project in projects)
                    {
                        string folder = (project.IsPublished == 1 ? BackupArchiveFolder.Published : BackupArchiveFolder.Drafts).ToFolderName();
                        string entryPath = $"projects/{folder}/{project.Slug}.md";

                        ZipArchiveEntry entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
                        await using Stream entryStream = entry.Open();
                        await using StreamWriter writer = new(entryStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                        await writer.WriteAsync(BuildProjectMarkdown(project)).ConfigureAwait(false);
                    }

                    ZipArchiveEntry tagsEntry = archive.CreateEntry("tags.json", CompressionLevel.Optimal);
                    await using Stream tagsStream = tagsEntry.Open();
                    await using Utf8JsonWriter jsonWriter = new(tagsStream, new JsonWriterOptions { Indented = true });
                    jsonWriter.WriteStartArray();
                    foreach (Tag tag in tags)
                    {
                        jsonWriter.WriteStartObject();
                        jsonWriter.WriteString("id", tag.Id);
                        jsonWriter.WriteString("name", tag.Name);
                        jsonWriter.WriteString("slug", tag.Slug);
                        jsonWriter.WriteString("createdAt", tag.CreatedAt);
                        jsonWriter.WriteString("updatedAt", tag.UpdatedAt);
                        jsonWriter.WriteEndObject();
                    }

                    jsonWriter.WriteEndArray();
                    await jsonWriter.FlushAsync(cancellationToken).ConfigureAwait(false);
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
        sb.AppendLine(CultureInfo.InvariantCulture, $"id: {QuoteYaml(post.Id)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"slug: {QuoteYaml(post.Slug)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"title: {QuoteYaml(post.Title)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"summary: {QuoteYaml(post.Summary)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"category: {QuoteYaml(post.Category)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"status: {(post.IsPublished == 1 ? PostStatusFilter.Published : PostStatusFilter.Draft).ToQueryValue()}");

        if (!string.IsNullOrWhiteSpace(post.CoverImageUrl))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"cover_image_url: {QuoteYaml(post.CoverImageUrl)}");
        }

        if (!string.IsNullOrWhiteSpace(post.PublishedAt))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"published_at: {QuoteYaml(post.PublishedAt)}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"created_at: {QuoteYaml(post.CreatedAt)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"updated_at: {QuoteYaml(post.UpdatedAt)}");

        if (tagNames.Count > 0)
        {
            sb.Append("tags: [");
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
        sb.AppendLine(CultureInfo.InvariantCulture, $"id: {QuoteYaml(project.Id)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"slug: {QuoteYaml(project.Slug)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"name: {QuoteYaml(project.Name)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"tagline: {QuoteYaml(project.Tagline)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"category: {QuoteYaml(project.Category)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"featured_order: {project.FeaturedOrder}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"status: {(project.IsPublished == 1 ? PostStatusFilter.Published : PostStatusFilter.Draft).ToQueryValue()}");

        if (!string.IsNullOrWhiteSpace(project.RepoUrl))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"repo_url: {QuoteYaml(project.RepoUrl)}");
        }

        if (!string.IsNullOrWhiteSpace(project.LiveUrl))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"live_url: {QuoteYaml(project.LiveUrl)}");
        }

        if (!string.IsNullOrWhiteSpace(project.CoverImageUrl))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"cover_image_url: {QuoteYaml(project.CoverImageUrl)}");
        }

        if (!string.IsNullOrWhiteSpace(project.TechTagsJson))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"tech_tags_json: {QuoteYaml(project.TechTagsJson)}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"created_at: {QuoteYaml(project.CreatedAt)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"updated_at: {QuoteYaml(project.UpdatedAt)}");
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
