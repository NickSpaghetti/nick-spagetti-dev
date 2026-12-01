using Microsoft.Extensions.Logging.Abstractions;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class ProjectAndSitemapTests
{
    [Fact]
    public async Task ProjectService_CreateUpdateDelete_WorksEndToEnd()
    {
        InMemoryProjectDataAccess data = new();
        ProjectService service = new(data, TimeProvider.System, NullLogger<ProjectService>.Instance);

        ProjectResult createdResult = await service.CreateAsync(
            new CreateProjectRequest(
                "BeastCoast Engine",
                "BeastCoast",
                "Custom C# 15 game engine",
                "# BeastCoast",
                "beastcoast",
                RepoUrl: "https://github.com/NickSpaghetti/beastcoast",
                TechTagsCsv: "C# 15, .NET 11, SDL3",
                FeaturedOrder: 1,
                CoverImageUrl: "https://media.nickspaghetti.dev/posts/2026/11/cover.webp",
                IsPublished: true),
            TestContext.Current.CancellationToken);

        Project created = Assert.IsType<Project>(createdResult.Value);
        Assert.Equal("beastcoast-engine", created.Slug);
        Assert.Contains("C# 15", created.TechTagsJson, StringComparison.Ordinal);

        ProjectResult updatedResult = await service.UpdateAsync(
            created.Id,
            new CreateProjectRequest(
                created.Slug,
                "BeastCoast v2",
                "Updated tagline",
                "# BeastCoast v2",
                "beastcoast",
                IsPublished: true),
            TestContext.Current.CancellationToken);

        Project updated = Assert.IsType<Project>(updatedResult.Value);
        Assert.Equal("BeastCoast v2", updated.Name);

        DeleteProjectResult deletedResult = await service.DeleteAsync(created.Id, TestContext.Current.CancellationToken);
        Assert.IsType<DeletedResult>(deletedResult.Value);
    }

    [Fact]
    public async Task ProjectService_InvalidUrl_ReturnsValidationError()
    {
        InMemoryProjectDataAccess data = new();
        ProjectService service = new(data, TimeProvider.System, NullLogger<ProjectService>.Instance);

        ProjectResult result = await service.CreateAsync(
            new CreateProjectRequest("bad-url", "Bad", "Tagline", "# Body", "repo", RepoUrl: "javascript:alert(1)"),
            TestContext.Current.CancellationToken);

        Assert.IsType<ProjectValidationException>(result.Value);
    }

    [Fact]
    public void SitemapService_BuildsValidXmlWithPostsAndProjects()
    {
        string xml = SitemapService.BuildSitemap(
            "https://nickspaghetti.dev",
            [new Post { Slug = "hello-world", UpdatedAt = "2026-11-30T00:00:00Z" }],
            [new Project { Slug = "beastcoast", UpdatedAt = "2026-11-29T00:00:00Z" }]);

        Assert.Contains("encoding=\"utf-8\"", xml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<loc>https://nickspaghetti.dev/</loc>", xml, StringComparison.Ordinal);
        Assert.Contains("<loc>https://nickspaghetti.dev/projects/beastcoast</loc>", xml, StringComparison.Ordinal);
        Assert.Contains("<loc>https://nickspaghetti.dev/posts/hello-world</loc>", xml, StringComparison.Ordinal);
    }

    private sealed class InMemoryProjectDataAccess : IProjectDataAccess
    {
        private readonly List<Project> _projects = [];

        public ValueTask<IReadOnlyList<Project>> SelectAllAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlyList<Project>>(_projects.Where(p => p.IsDeleted == 0).ToList());

        public ValueTask<IReadOnlyList<Project>> SelectPublishedAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlyList<Project>>(_projects.Where(p => p.IsDeleted == 0 && p.IsPublished == 1).ToList());

        public ValueTask<IReadOnlyList<Project>> SelectPublishedByCategoryAsync(string category, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlyList<Project>>(_projects.Where(p => p.IsDeleted == 0 && p.IsPublished == 1 && p.Category == category).ToList());

        public ValueTask<IReadOnlyList<Project>> SelectPublishedPagedAsync(int limit, int offset, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlyList<Project>>(_projects.Where(p => p.IsDeleted == 0 && p.IsPublished == 1).Skip(offset).Take(limit).ToList());

        public ValueTask<IReadOnlyList<Project>> SelectPublishedByCategoryPagedAsync(string category, int limit, int offset, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlyList<Project>>(_projects.Where(p => p.IsDeleted == 0 && p.IsPublished == 1 && p.Category == category).Skip(offset).Take(limit).ToList());

        public ValueTask<Project?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(_projects.FirstOrDefault(p => p.IsDeleted == 0 && p.Slug == slug));

        public ValueTask<Project?> SelectByIdAsync(string id, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(_projects.FirstOrDefault(p => p.IsDeleted == 0 && p.Id == id));

        public ValueTask<int> InsertAsync(Project project, CancellationToken cancellationToken = default)
        {
            _projects.Add(project);
            return ValueTask.FromResult(1);
        }

        public ValueTask<int> UpdateAsync(Project project, CancellationToken cancellationToken = default)
        {
            int idx = _projects.FindIndex(p => p.Id == project.Id && p.IsDeleted == 0);
            if (idx < 0) return ValueTask.FromResult(0);
            _projects[idx] = project;
            return ValueTask.FromResult(1);
        }

        public ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default)
        {
            int idx = _projects.FindIndex(p => p.Id == id && p.IsDeleted == 0);
            if (idx < 0) return ValueTask.FromResult(0);
            _projects[idx] = _projects[idx] with { IsDeleted = 1, DeletedAt = deletedAtUtc };
            return ValueTask.FromResult(1);
        }
    }
}
