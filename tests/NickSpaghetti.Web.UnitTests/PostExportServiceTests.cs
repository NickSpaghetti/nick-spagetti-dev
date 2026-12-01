using System.IO.Compression;
using Microsoft.Extensions.Logging.Abstractions;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class PostExportServiceTests
{
    [Fact]
    public async Task ExportPostsZipAsync_SeparatesPublishedAndDraftFoldersWithFrontmatter()
    {
        Post[] posts =
        [
            new Post
            {
                Id = "exp000000001",
                Slug = "live-post",
                Title = "Live Post",
                Summary = "Published summary",
                BodyMarkdown = "# Live Content",
                Category = "devlog",
                PublishedAt = "2026-11-30T10:00:00Z",
                CreatedAt = "2026-11-30T09:00:00Z",
                UpdatedAt = "2026-11-30T10:00:00Z",
                IsPublished = 1,
                IsDeleted = 0,
            },
            new Post
            {
                Id = "exp000000002",
                Slug = "wip-draft",
                Title = "WIP Draft",
                Summary = "Draft summary",
                BodyMarkdown = "# Draft Notes",
                Category = "homelab",
                PublishedAt = null,
                CreatedAt = "2026-11-30T11:00:00Z",
                UpdatedAt = "2026-11-30T11:00:00Z",
                IsPublished = 0,
                IsDeleted = 0,
            },
        ];

        Tag[] tags =
        [
            new Tag { Id = "tag000000001", Name = "dotnet", Slug = "dotnet", CreatedAt = "2026-11-30T00:00:00Z", UpdatedAt = "2026-11-30T00:00:00Z" },
        ];

        PostExportService service = new(
            new FakePostDataAccess(posts),
            new FakeTagDataAccess(tags),
            TimeProvider.System,
            NullLogger<PostExportService>.Instance);

        ExportResult result = await service.ExportPostsZipAsync(TestContext.Current.CancellationToken);
        ExportedZip zip = Assert.IsType<ExportedZip>(result.Value);

        Assert.EndsWith(".zip", zip.FileName, StringComparison.Ordinal);

        using MemoryStream ms = new(zip.Bytes);
        using ZipArchive archive = new(ms, ZipArchiveMode.Read);

        ZipArchiveEntry? pubEntry = archive.GetEntry("published/live-post.md");
        ZipArchiveEntry? draftEntry = archive.GetEntry("drafts/wip-draft.md");
        Assert.NotNull(pubEntry);
        Assert.NotNull(draftEntry);

        using StreamReader pubReader = new(pubEntry.Open());
        string pubText = await pubReader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("title: \"Live Post\"", pubText, StringComparison.Ordinal);
        Assert.Contains("status: published", pubText, StringComparison.Ordinal);
        Assert.Contains("tags: [\"dotnet\"]", pubText, StringComparison.Ordinal);
        Assert.Contains("# Live Content", pubText, StringComparison.Ordinal);

        using StreamReader draftReader = new(draftEntry.Open());
        string draftText = await draftReader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("status: draft", draftText, StringComparison.Ordinal);
        Assert.Contains("# Draft Notes", draftText, StringComparison.Ordinal);
    }

    private sealed class FakePostDataAccess(IReadOnlyList<Post> posts) : IPostDataAccess
    {
        public ValueTask<IReadOnlyList<Post>> SelectAllAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SelectAdminAllPagedAsync(int limit, int offset, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SelectAdminByStatusPagedAsync(int isPublished, int limit, int offset, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SearchAdminAllPagedAsync(string likePattern, int limit, int offset, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SearchAdminByStatusPagedAsync(int isPublished, string likePattern, int limit, int offset, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<AdminPostCounts> SelectAdminStatusCountsAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(new AdminPostCounts());
        public ValueTask<AdminPostCounts> SearchAdminStatusCountsAsync(string likePattern, CancellationToken cancellationToken = default) => ValueTask.FromResult(new AdminPostCounts());
        public ValueTask<long> CountAdminAllAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult((long)posts.Count);
        public ValueTask<long> CountAdminByStatusAsync(int isPublished, CancellationToken cancellationToken = default) => ValueTask.FromResult((long)posts.Count);
        public ValueTask<long> CountSearchAdminAllAsync(string likePattern, CancellationToken cancellationToken = default) => ValueTask.FromResult((long)posts.Count);
        public ValueTask<long> CountSearchAdminByStatusAsync(int isPublished, string likePattern, CancellationToken cancellationToken = default) => ValueTask.FromResult((long)posts.Count);
        public ValueTask<IReadOnlyList<Post>> SelectPublishedAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SelectPublishedByCategoryAsync(string category, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SelectPublishedPagedAsync(int limit, int offset, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SelectPublishedByCategoryPagedAsync(string category, int limit, int offset, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SelectPublishedByTagPagedAsync(string tagSlug, int limit, int offset, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SearchPublishedAsync(string likePattern, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SearchPublishedByCategoryAsync(string category, string likePattern, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SearchPublishedPagedAsync(string likePattern, int limit, int offset, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<IReadOnlyList<Post>> SearchPublishedByCategoryPagedAsync(string category, string likePattern, int limit, int offset, CancellationToken cancellationToken = default) => ValueTask.FromResult(posts);
        public ValueTask<Post?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default) => ValueTask.FromResult<Post?>(null);
        public ValueTask<Post?> SelectByIdAsync(string id, CancellationToken cancellationToken = default) => ValueTask.FromResult<Post?>(null);
        public ValueTask<int> InsertAsync(Post post, CancellationToken cancellationToken = default) => ValueTask.FromResult(1);
        public ValueTask<int> UpdateAsync(Post post, CancellationToken cancellationToken = default) => ValueTask.FromResult(1);
        public ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default) => ValueTask.FromResult(1);
    }

    private sealed class FakeTagDataAccess(IReadOnlyList<Tag> tags) : ITagDataAccess
    {
        public ValueTask<IReadOnlyList<Tag>> SelectAllAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(tags);
        public ValueTask<IReadOnlyList<Tag>> SelectByPostIdAsync(string postId, CancellationToken cancellationToken = default) => ValueTask.FromResult(tags);
        public ValueTask<IReadOnlyList<PostTagMapping>> SelectAllPostTagMappingsAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlyList<PostTagMapping>>(
                [.. tags.Select(t => new PostTagMapping { PostId = "exp000000001", TagName = t.Name })]);
        public ValueTask<Tag?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default) => ValueTask.FromResult<Tag?>(null);
        public ValueTask<Tag?> SelectByIdAsync(string id, CancellationToken cancellationToken = default) => ValueTask.FromResult<Tag?>(null);
        public ValueTask<int> InsertAsync(Tag tag, CancellationToken cancellationToken = default) => ValueTask.FromResult(1);
        public ValueTask<int> UpdateAsync(Tag tag, CancellationToken cancellationToken = default) => ValueTask.FromResult(1);
        public ValueTask<int> DeletePostTagsAsync(string postId, CancellationToken cancellationToken = default) => ValueTask.FromResult(1);
        public ValueTask<int> InsertPostTagAsync(string postId, string tagId, CancellationToken cancellationToken = default) => ValueTask.FromResult(1);
        public ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default) => ValueTask.FromResult(1);
    }
}
