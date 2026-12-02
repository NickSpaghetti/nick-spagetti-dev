using System.IO.Compression;
using Microsoft.Extensions.Logging.Abstractions;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NSubstitute;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class PostExportServiceTests
{
    [Fact]
    public async Task ExportPostsZipAsync_BuildsManifestPostsProjectsAndTagsArchive()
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

        Project[] projects =
        [
            new Project
            {
                Id = "prj000000001",
                Slug = "beastcoast",
                Name = "BeastCoast",
                Tagline = "Custom 2D engine",
                DescriptionMarkdown = "# BeastCoast Architecture",
                RepoUrl = "https://github.com/NickSpaghetti/beastcoast",
                Category = "beastcoast",
                TechTagsJson = "[\"C# 15\"]",
                FeaturedOrder = 1,
                CreatedAt = "2026-11-30T08:00:00Z",
                UpdatedAt = "2026-11-30T08:00:00Z",
                IsPublished = 1,
                IsDeleted = 0,
            },
        ];

        Tag[] tags =
        [
            new Tag { Id = "tag000000001", Name = "dotnet", Slug = "dotnet", CreatedAt = "2026-11-30T00:00:00Z", UpdatedAt = "2026-11-30T00:00:00Z" },
        ];

        IPostDataAccess postData = Substitute.For<IPostDataAccess>();
        postData.SelectAllAsync(Arg.Any<CancellationToken>()).Returns(new ValueTask<IReadOnlyList<Post>>(posts));

        IProjectDataAccess projectData = Substitute.For<IProjectDataAccess>();
        projectData.SelectAllForExportAsync(Arg.Any<CancellationToken>()).Returns(new ValueTask<IReadOnlyList<Project>>(projects));

        ITagDataAccess tagData = Substitute.For<ITagDataAccess>();
        tagData.SelectAllAsync(Arg.Any<CancellationToken>()).Returns(new ValueTask<IReadOnlyList<Tag>>(tags));
        tagData.SelectAllPostTagMappingsAsync(Arg.Any<CancellationToken>())
            .Returns(new ValueTask<IReadOnlyList<PostTagMapping>>([new PostTagMapping { PostId = "exp000000001", TagName = "dotnet" }]));

        PostExportService service = new(
            postData,
            projectData,
            tagData,
            TimeProvider.System,
            NullLogger<PostExportService>.Instance);

        ExportResult result = await service.ExportPostsZipAsync(TestContext.Current.CancellationToken);
        ExportedZip zip = Assert.IsType<ExportedZip>(result.Value);

        Assert.Matches(@"^nick-spaghetti-backup-\d{4}-\d{2}-\d{2}T\d{2}-\d{2}-\d{2}Z\.zip$", zip.FileName);

        using MemoryStream ms = new(zip.Bytes);
        using ZipArchive archive = new(ms, ZipArchiveMode.Read);

        ZipArchiveEntry? manifestEntry = archive.GetEntry("manifest.json");
        ZipArchiveEntry? pubEntry = archive.GetEntry("posts/published/live-post.md");
        ZipArchiveEntry? draftEntry = archive.GetEntry("posts/drafts/wip-draft.md");
        ZipArchiveEntry? projectEntry = archive.GetEntry("projects/published/beastcoast.md");
        ZipArchiveEntry? tagsEntry = archive.GetEntry("tags.json");
        Assert.NotNull(manifestEntry);
        Assert.NotNull(pubEntry);
        Assert.NotNull(draftEntry);
        Assert.NotNull(projectEntry);
        Assert.NotNull(tagsEntry);

        using StreamReader manifestReader = new(manifestEntry.Open());
        string manifestText = await manifestReader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"schema\": \"nickspaghetti.backup\"", manifestText, StringComparison.Ordinal);
        Assert.Contains("\"formatVersion\": 1", manifestText, StringComparison.Ordinal);
        Assert.Contains("\"posts\": 2", manifestText, StringComparison.Ordinal);
        Assert.Contains("\"projects\": 1", manifestText, StringComparison.Ordinal);
        Assert.Contains("\"tags\": 1", manifestText, StringComparison.Ordinal);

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

        using StreamReader projReader = new(projectEntry.Open());
        string projText = await projReader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("name: \"BeastCoast\"", projText, StringComparison.Ordinal);
        Assert.Contains("# BeastCoast Architecture", projText, StringComparison.Ordinal);

        using StreamReader tagsReader = new(tagsEntry.Open());
        string tagsText = await tagsReader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"slug\": \"dotnet\"", tagsText, StringComparison.Ordinal);
    }
}
