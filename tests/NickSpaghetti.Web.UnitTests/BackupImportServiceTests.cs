using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NickSpaghetti.Web.Configuration;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Enums;
using NickSpaghetti.Web.Services;
using NickSpaghetti.Web.Services.Orchestrations;
using NSubstitute;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class BackupImportServiceTests
{
    [Fact]
    public async Task PreviewAndApply_ZipBackup_ImportsAllItemsAsDraftsAndReconcilesDuplicates()
    {
        Post existingPost = new()
        {
            Id = "postexist001",
            Slug = "existing-post",
            Title = "Old Title",
            Summary = "Old summary",
            BodyMarkdown = "Old body",
            Category = "devlog",
            CreatedAt = "2026-11-01T00:00:00Z",
            UpdatedAt = "2026-11-01T00:00:00Z",
            PublishedAt = "2026-11-01T00:00:00Z",
            IsPublished = 1,
            IsDeleted = 0,
        };

        (BackupImportService service, List<Post> posts, List<Project> projects, List<Tag> tags) = CreateService([existingPost], [], []);

        byte[] zipBytes = BuildZip(
            ("manifest.json", """{"schema":"nickspaghetti.backup","formatVersion":1,"exportedAt":"2026-12-02T12:00:00Z","counts":{"posts":2,"projects":1,"tags":1}}"""),
            ("tags.json", """[{"name":"dotnet","slug":"dotnet"}]"""),
            ("posts/published/new-post.md", """
                ---
                slug: "new-post"
                title: "New Post"
                summary: "Fresh summary"
                category: "blog"
                tags: ["dotnet"]
                ---

                # Hello

                Safe [link](https://nickspaghetti.dev) and ![img](https://media.nickspaghetti.dev/a.png).
                """),
            ("posts/published/existing-post.md", """
                ---
                slug: "existing-post"
                title: "Updated Title"
                summary: "Updated summary"
                category: "devlog"
                ---

                # Overwritten Body
                """),
            ("projects/published/my-engine.md", """
                ---
                slug: "my-engine"
                name: "My Engine"
                tagline: "2D engine"
                category: "beastcoast"
                featured_order: 2
                repo_url: "https://github.com/NickSpaghetti/my-engine"
                tech_tags_json: "[\"C# 15\"]"
                ---

                # Engine Docs
                """));

        using MemoryStream ms = new(zipBytes);
        BackupImportPreview preview = await service.PreviewZipAsync("nick@example.com", ms, "backup.zip", TestContext.Current.CancellationToken);

        Assert.Empty(preview.GlobalErrors);
        Assert.NotNull(preview.Manifest);
        Assert.Equal(1, preview.Manifest.FormatVersion);
        Assert.Single(preview.Tags);
        Assert.Equal(ImportItemStatus.New, preview.Tags[0].Status);
        Assert.Single(preview.Projects);
        Assert.Equal(ImportItemStatus.New, preview.Projects[0].Status);
        Assert.Equal(2, preview.Posts.Count);

        ImportPostPreview newPost = Assert.Single(preview.Posts, p => p.Slug == "new-post");
        ImportPostPreview dupPost = Assert.Single(preview.Posts, p => p.Slug == "existing-post");
        Assert.Equal(ImportItemStatus.New, newPost.Status);
        Assert.Equal(ImportItemStatus.Duplicate, dupPost.Status);
        Assert.True(dupPost.ExistingIsPublished);
        Assert.NotEmpty(dupPost.MetadataDiffs);
        Assert.NotEmpty(dupPost.BodyDiff);

        ImportApplySelection selection = new(
            SelectedNewTagSlugs: new HashSet<string>(["dotnet"], StringComparer.OrdinalIgnoreCase),
            SelectedNewProjectKeys: new HashSet<string>([preview.Projects[0].Key]),
            ProjectDuplicateResolutions: new Dictionary<string, DuplicateResolution>(),
            SelectedNewPostKeys: new HashSet<string>([newPost.Key]),
            PostDuplicateResolutions: new Dictionary<string, DuplicateResolution>
            {
                [dupPost.Key] = DuplicateResolution.OverwriteAsDraft,
            });

        // Wrong admin subject cannot apply another admin's staged preview
        BackupImportApplyResult wrongOwner = await service.ApplyAsync("other@example.com", preview.ImportId, selection, TestContext.Current.CancellationToken);
        Assert.False(wrongOwner.Success);
        Assert.NotNull(wrongOwner.FatalError);

        BackupImportApplyResult result = await service.ApplyAsync("nick@example.com", preview.ImportId, selection, TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        Assert.Equal(1, result.TagsCreated);
        Assert.Equal(1, result.ProjectsCreated);
        Assert.Equal(1, result.PostsCreated);
        Assert.Equal(1, result.PostsOverwritten);
        Assert.Equal(2, posts.Count);
        Assert.All(posts, p => Assert.Equal(0, p.IsPublished));
        Assert.Single(projects);
        Assert.Equal(0, projects[0].IsPublished);
        Assert.Single(tags);
    }

    [Fact]
    public async Task PreviewZip_InvalidArchives_BlockImportWithGlobalErrorsAndNoStagedSession()
    {
        (BackupImportService service, List<Post> posts, _, _) = CreateService([], [], []);
        ImportApplySelection emptySelection = new(
            new HashSet<string>(), new HashSet<string>(), new Dictionary<string, DuplicateResolution>(),
            new HashSet<string>(), new Dictionary<string, DuplicateResolution>());

        byte[][] badZips =
        [
            BuildZip(("posts/published/a.md", "---\ntitle: A\n---\nBody")),
            BuildZip(("manifest.json", """{"schema":"nickspaghetti.backup","formatVersion":2,"exportedAt":"2026-12-02T12:00:00Z","counts":{"posts":0,"projects":0,"tags":0}}""")),
            BuildZip(
                ("manifest.json", """{"schema":"nickspaghetti.backup","formatVersion":1,"exportedAt":"2026-12-02T12:00:00Z","counts":{"posts":0,"projects":0,"tags":0}}"""),
                ("evil.exe", "boom")),
            BuildZip(
                ("manifest.json", """{"schema":"nickspaghetti.backup","formatVersion":1,"exportedAt":"2026-12-02T12:00:00Z","counts":{"posts":0,"projects":0,"tags":0}}"""),
                ("../escape.md", "boom")),
        ];

        foreach (byte[] badZip in badZips)
        {
            using MemoryStream ms = new(badZip);
            BackupImportPreview preview = await service.PreviewZipAsync("nick@example.com", ms, "bad.zip", TestContext.Current.CancellationToken);
            Assert.NotEmpty(preview.GlobalErrors);

            BackupImportApplyResult apply = await service.ApplyAsync("nick@example.com", preview.ImportId, emptySelection, TestContext.Current.CancellationToken);
            Assert.False(apply.Success);
            Assert.NotNull(apply.FatalError);
        }

        Assert.Empty(posts);
    }

    [Fact]
    public async Task PreviewMarkdown_RejectsHttpAndJavascriptLinksAutolinksAndImages()
    {
        (BackupImportService service, _, _, _) = CreateService([], [], []);

        const string md = """
            ---
            slug: "unsafe-post"
            title: "Unsafe Post"
            summary: "Tests URL rules"
            category: "homelab"
            cover_image_url: "http://insecure.example.com/cover.png"
            ---

            Click [xss](javascript:alert(1)) or <javascript:alert(2)> or [http](http://example.com) and ![img](http://localhost:9000/a.png).
            Email <nick@nickspaghetti.dev> is allowed.
            """;

        using MemoryStream ms = new(Encoding.UTF8.GetBytes(md));
        BackupImportPreview preview = await service.PreviewMarkdownAsync("nick@example.com", ms, "unsafe-post.md", MarkdownImportKind.Post, TestContext.Current.CancellationToken);

        ImportPostPreview post = Assert.Single(preview.Posts);
        Assert.Equal(ImportItemStatus.Error, post.Status);
        Assert.False(preview.HasActionableItems);
        Assert.True(post.Errors.Count >= 5);
        Assert.DoesNotContain(post.Errors, e => e.Contains("nick@nickspaghetti.dev", StringComparison.Ordinal));

        string rendered = MarkdownService.RenderToHtml("Bad <javascript:alert(2)> and [x](javascript:alert(1))");
        Assert.DoesNotContain("javascript:", rendered, StringComparison.OrdinalIgnoreCase);
    }

    private static (BackupImportService Service, List<Post> Posts, List<Project> Projects, List<Tag> Tags) CreateService(
        IEnumerable<Post> seedPosts,
        IEnumerable<Project> seedProjects,
        IEnumerable<Tag> seedTags)
    {
        List<Post> posts = [.. seedPosts];
        List<Project> projects = [.. seedProjects];
        List<Tag> tags = [.. seedTags];

        IPostDataAccess postData = Substitute.For<IPostDataAccess>();
        postData.SelectAllAsync(Arg.Any<CancellationToken>()).Returns(_ => new ValueTask<IReadOnlyList<Post>>(posts.Where(p => p.IsDeleted == 0).ToList()));
        postData.SelectBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c => new ValueTask<Post?>(posts.FirstOrDefault(p => p.IsDeleted == 0 && p.Slug == c.Arg<string>())));
        postData.SelectByIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c => new ValueTask<Post?>(posts.FirstOrDefault(p => p.IsDeleted == 0 && p.Id == c.Arg<string>())));
        postData.InsertAsync(Arg.Any<Post>(), Arg.Any<CancellationToken>()).Returns(c => { posts.Add(c.Arg<Post>()); return new ValueTask<int>(1); });
        postData.UpdateAsync(Arg.Any<Post>(), Arg.Any<CancellationToken>()).Returns(c =>
        {
            Post updated = c.Arg<Post>();
            int idx = posts.FindIndex(p => p.Id == updated.Id);
            if (idx < 0) return new ValueTask<int>(0);
            posts[idx] = updated;
            return new ValueTask<int>(1);
        });

        IProjectDataAccess projectData = Substitute.For<IProjectDataAccess>();
        projectData.SelectAllAsync(Arg.Any<CancellationToken>()).Returns(_ => new ValueTask<IReadOnlyList<Project>>(projects.Where(p => p.IsDeleted == 0).ToList()));
        projectData.SelectAllForExportAsync(Arg.Any<CancellationToken>()).Returns(_ => new ValueTask<IReadOnlyList<Project>>(projects.Where(p => p.IsDeleted == 0).ToList()));
        projectData.SelectBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c => new ValueTask<Project?>(projects.FirstOrDefault(p => p.IsDeleted == 0 && p.Slug == c.Arg<string>())));
        projectData.SelectByIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c => new ValueTask<Project?>(projects.FirstOrDefault(p => p.IsDeleted == 0 && p.Id == c.Arg<string>())));
        projectData.InsertAsync(Arg.Any<Project>(), Arg.Any<CancellationToken>()).Returns(c => { projects.Add(c.Arg<Project>()); return new ValueTask<int>(1); });
        projectData.UpdateAsync(Arg.Any<Project>(), Arg.Any<CancellationToken>()).Returns(c =>
        {
            Project updated = c.Arg<Project>();
            int idx = projects.FindIndex(p => p.Id == updated.Id);
            if (idx < 0) return new ValueTask<int>(0);
            projects[idx] = updated;
            return new ValueTask<int>(1);
        });

        ITagDataAccess tagData = Substitute.For<ITagDataAccess>();
        tagData.SelectAllAsync(Arg.Any<CancellationToken>()).Returns(_ => new ValueTask<IReadOnlyList<Tag>>(tags.Where(t => t.IsDeleted == 0).ToList()));
        tagData.SelectBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c => new ValueTask<Tag?>(tags.FirstOrDefault(t => t.IsDeleted == 0 && t.Slug == c.Arg<string>())));
        tagData.InsertAsync(Arg.Any<Tag>(), Arg.Any<CancellationToken>()).Returns(c => { tags.Add(c.Arg<Tag>()); return new ValueTask<int>(1); });
        tagData.DeletePostTagsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ValueTask<int>(1));
        tagData.InsertPostTagAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new ValueTask<int>(1));

        PostService postService = new(postData, TimeProvider.System, NullLogger<PostService>.Instance);
        ProjectService projectService = new(projectData, TimeProvider.System, NullLogger<ProjectService>.Instance);
        TagService tagService = new(tagData, TimeProvider.System, NullLogger<TagService>.Instance);
        AdminOrchestrationService adminOrchestration = new(postService, projectService, tagService);
        BackupImportStore store = new(TimeProvider.System, Options.Create(new BackupImportStoreOptions()));
        BackupImportService service = new(
            postData,
            projectData,
            tagData,
            adminOrchestration,
            projectService,
            tagService,
            store,
            NullLogger<BackupImportService>.Instance);

        return (service, posts, projects, tags);
    }

    private static byte[] BuildZip(params (string Path, string Content)[] entries)
    {
        using MemoryStream ms = new();
        using (ZipArchive archive = new(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string path, string content) in entries)
            {
                ZipArchiveEntry entry = archive.CreateEntry(path);
                using StreamWriter writer = new(entry.Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }

        return ms.ToArray();
    }
}
