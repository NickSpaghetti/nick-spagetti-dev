using Microsoft.Extensions.Logging.Abstractions;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NSubstitute;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class ProjectAndSitemapTests
{
    [Fact]
    public async Task ProjectService_CreateUpdateDelete_PersistsExpectedState()
    {
        IProjectDataAccess data = Substitute.For<IProjectDataAccess>();
        Project? stored = null;

        data.SelectBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => new ValueTask<Project?>(stored is not null && stored.Slug == call.Arg<string>() ? stored : null));
        data.SelectByIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => new ValueTask<Project?>(stored is not null && stored.Id == call.Arg<string>() ? stored : null));
        data.InsertAsync(Arg.Any<Project>(), Arg.Any<CancellationToken>())
            .Returns(call => { stored = call.Arg<Project>(); return new ValueTask<int>(1); });
        data.UpdateAsync(Arg.Any<Project>(), Arg.Any<CancellationToken>())
            .Returns(call => { stored = call.Arg<Project>(); return new ValueTask<int>(1); });
        data.SoftDeleteByIdAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<int>(1));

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
        await data.Received(1).SoftDeleteByIdAsync(created.Id, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProjectService_InvalidUrl_ReturnsValidationErrorWithoutInserting()
    {
        IProjectDataAccess data = Substitute.For<IProjectDataAccess>();
        ProjectService service = new(data, TimeProvider.System, NullLogger<ProjectService>.Instance);

        ProjectResult result = await service.CreateAsync(
            new CreateProjectRequest("bad-url", "Bad", "Tagline", "# Body", "repo", RepoUrl: "javascript:alert(1)"),
            TestContext.Current.CancellationToken);

        Assert.IsType<ProjectValidationException>(result.Value);
        await data.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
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
}
