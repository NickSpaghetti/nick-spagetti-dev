using Microsoft.Extensions.Logging.Abstractions;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NSubstitute;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class TagServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidNewTag_InsertsNormalizedTagAndReturnsIt()
    {
        ITagDataAccess dataAccess = Substitute.For<ITagDataAccess>();
        dataAccess.SelectBySlugAsync("csharp", Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Tag?>((Tag?)null));
        dataAccess.InsertAsync(Arg.Any<Tag>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<int>(1));

        TagService service = new(dataAccess, TimeProvider.System, NullLogger<TagService>.Instance);
        TagResult result = await service.CreateAsync("C#", TestContext.Current.CancellationToken);

        Tag created = Assert.IsType<Tag>(result.Value);
        Assert.Equal("C#", created.Name);
        Assert.Equal("csharp", created.Slug);
        await dataAccess.Received(1).InsertAsync(
            Arg.Is<Tag>(t => t.Name == "C#" && t.Slug == "csharp"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_DuplicateSlug_ReturnsValidationErrorWithoutInserting()
    {
        ITagDataAccess dataAccess = Substitute.For<ITagDataAccess>();
        dataAccess.SelectBySlugAsync("dotnet", Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Tag?>(new Tag { Id = "tag000000001", Name = "dotnet", Slug = "dotnet" }));

        TagService service = new(dataAccess, TimeProvider.System, NullLogger<TagService>.Instance);
        TagResult result = await service.CreateAsync("dotnet", TestContext.Current.CancellationToken);

        Assert.IsType<TagValidationException>(result.Value);
        await dataAccess.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }

    [Theory]
    [InlineData("c# dotnet")]
    [InlineData("dotnet; homelab")]
    [InlineData("dotnet,")]
    [InlineData(",dotnet")]
    [InlineData("dotnet,,homelab")]
    [InlineData("bad!tag")]
    public async Task SyncPostTagsAsync_InvalidTagsCsv_ReturnsValidationErrorWithoutModifyingStorage(string invalidCsv)
    {
        ITagDataAccess dataAccess = Substitute.For<ITagDataAccess>();
        TagService service = new(dataAccess, TimeProvider.System, NullLogger<TagService>.Instance);

        TagListResult result = await service.SyncPostTagsAsync("post00000001", invalidCsv, TestContext.Current.CancellationToken);

        Assert.IsType<TagValidationException>(result.Value);
        await dataAccess.DidNotReceiveWithAnyArgs().DeletePostTagsAsync(default!, default);
        await dataAccess.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
        await dataAccess.DidNotReceiveWithAnyArgs().InsertPostTagAsync(default!, default!, default);
    }

    [Fact]
    public async Task SyncPostTagsAsync_ValidMixedExistingAndNewTags_ReusesExistingAndCreatesMissing()
    {
        ITagDataAccess dataAccess = Substitute.For<ITagDataAccess>();
        Tag existing = new() { Id = "tag000000001", Name = "dotnet", Slug = "dotnet" };
        dataAccess.SelectBySlugAsync("dotnet", Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Tag?>(existing));
        dataAccess.SelectBySlugAsync("esp32", Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Tag?>((Tag?)null));
        dataAccess.DeletePostTagsAsync("post00000001", Arg.Any<CancellationToken>())
            .Returns(new ValueTask<int>(1));
        dataAccess.InsertAsync(Arg.Any<Tag>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<int>(1));
        dataAccess.InsertPostTagAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<int>(1));

        TagService service = new(dataAccess, TimeProvider.System, NullLogger<TagService>.Instance);
        TagListResult result = await service.SyncPostTagsAsync("post00000001", "dotnet, esp32", TestContext.Current.CancellationToken);

        IReadOnlyList<Tag> synced = Assert.IsAssignableFrom<IReadOnlyList<Tag>>(result.Value);
        Assert.Equal(2, synced.Count);
        await dataAccess.Received(1).InsertAsync(Arg.Is<Tag>(t => t.Slug == "esp32"), Arg.Any<CancellationToken>());
        await dataAccess.Received(1).InsertPostTagAsync("post00000001", "tag000000001", Arg.Any<CancellationToken>());
        await dataAccess.Received(1).InsertPostTagAsync("post00000001", Arg.Is<string>(id => id != "tag000000001"), Arg.Any<CancellationToken>());
    }
}
