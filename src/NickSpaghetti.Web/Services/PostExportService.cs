using System.Globalization;
using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public interface IPostExportService
{
    ValueTask<ExportResult> ExportPostsZipAsync(CancellationToken cancellationToken = default);
}

public sealed partial class PostExportService(
    IPostDataAccess postDataAccess,
    ITagDataAccess tagDataAccess,
    TimeProvider timeProvider,
    ILogger<PostExportService> logger) : IPostExportService
{
    public async ValueTask<ExportResult> ExportPostsZipAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            IReadOnlyList<Post> posts = await postDataAccess.SelectAllAsync(cancellationToken).ConfigureAwait(false);
            IReadOnlyList<PostTagMapping> allMappings = await tagDataAccess.SelectAllPostTagMappingsAsync(cancellationToken).ConfigureAwait(false);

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

            using MemoryStream ms = new();
            using (ZipArchive archive = new(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (Post post in posts)
                {
                    IReadOnlyList<string> tagNames = tagsByPost.TryGetValue(post.Id, out List<string>? found) ? found : [];
                    string folder = post.IsPublished == 1 ? "published" : "drafts";
                    string entryPath = $"{folder}/{post.Slug}.md";

                    ZipArchiveEntry entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
                    await using Stream entryStream = entry.Open();
                    await using StreamWriter writer = new(entryStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                    await writer.WriteAsync(BuildMarkdownDocument(post, tagNames)).ConfigureAwait(false);
                }
            }

            string dateStamp = timeProvider.GetUtcNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return new ExportResult(new ExportedZip(ms.ToArray(), $"nick-spaghetti-posts-{dateStamp}.zip"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogExportFailed(logger, ex);
            return new PostDependencyException(new FailedPostStorageException(ex));
        }
    }

    private static string BuildMarkdownDocument(Post post, IReadOnlyList<string> tagNames)
    {
        StringBuilder sb = new(post.BodyMarkdown.Length + 256);
        sb.AppendLine("---");
        sb.AppendLine(CultureInfo.InvariantCulture, $"id: {QuoteYaml(post.Id)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"slug: {QuoteYaml(post.Slug)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"title: {QuoteYaml(post.Title)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"summary: {QuoteYaml(post.Summary)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"category: {QuoteYaml(post.Category)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"status: {(post.IsPublished == 1 ? "published" : "draft")}");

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
        sb.Append(post.BodyMarkdown);
        if (!post.BodyMarkdown.EndsWith('\n'))
        {
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static string QuoteYaml(string value)
    {
        string escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to build posts export zip archive")]
    private static partial void LogExportFailed(ILogger logger, Exception exception);
}
