using Microsoft.Extensions.Logging.Abstractions;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class PostServiceTests
{
    [Fact]
    public async Task GetPublishedAsync_ValidCategory_ReturnsMatchingPostsFromStorage()
    {
        IPostDataAccess dataAccess = Substitute.For<IPostDataAccess>();
        Post expected = new() { Id = "post00000001", Slug = "a", Title = "A", Category = "devlog", IsPublished = 1 };
        dataAccess.SelectPublishedByCategoryAsync("devlog", Arg.Any<CancellationToken>())
            .Returns(new ValueTask<IReadOnlyList<Post>>([expected]));

        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);
        PostListResult result = await service.GetPublishedAsync("devlog", cancellationToken: TestContext.Current.CancellationToken);

        IReadOnlyList<Post> posts = Assert.IsAssignableFrom<IReadOnlyList<Post>>(result.Value);
        Assert.Single(posts);
        Assert.Equal("a", posts[0].Slug);
    }

    [Fact]
    public async Task GetPublishedAsync_InvalidCategory_ReturnsValidationErrorWithoutQueryingStorage()
    {
        IPostDataAccess dataAccess = Substitute.For<IPostDataAccess>();
        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);

        PostListResult result = await service.GetPublishedAsync("invalid-category", cancellationToken: TestContext.Current.CancellationToken);

        PostValidationException ex = Assert.IsType<PostValidationException>(result.Value);
        InvalidPostException inner = Assert.IsType<InvalidPostException>(ex.InnerException);
        Assert.True(inner.Errors.ContainsKey("category"));
        await dataAccess.DidNotReceiveWithAnyArgs().SelectPublishedByCategoryAsync(default!, default);
        await dataAccess.DidNotReceiveWithAnyArgs().SelectPublishedAsync(default);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_PersistsNormalizedPostAndReturnsCreatedEntity()
    {
        IPostDataAccess dataAccess = Substitute.For<IPostDataAccess>();
        dataAccess.SelectBySlugAsync("hello-world", Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Post?>((Post?)null));
        dataAccess.InsertAsync(Arg.Any<Post>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<int>(1));

        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);
        CreatePostRequest request = new("HELLO-WORLD", "Hello World", "Summary", "# Body", "DEVLOG", "https://media.nickspaghetti.dev/a.png", true);

        PostResult result = await service.CreateAsync(request, TestContext.Current.CancellationToken);

        Post created = Assert.IsType<Post>(result.Value);
        Assert.Equal("hello-world", created.Slug);
        Assert.Equal("devlog", created.Category);
        Assert.Equal(1, created.IsPublished);
        Assert.NotNull(created.PublishedAt);
        await dataAccess.Received(1).InsertAsync(
            Arg.Is<Post>(p => p.Slug == "hello-world" && p.Category == "devlog" && p.IsPublished == 1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_DuplicateSlug_ReturnsConflictWithoutInserting()
    {
        IPostDataAccess dataAccess = Substitute.For<IPostDataAccess>();
        dataAccess.SelectBySlugAsync("taken-slug", Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Post?>(new Post { Id = "existing0001", Slug = "taken-slug" }));

        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);
        CreatePostRequest request = new("taken-slug", "Title", "Summary", "# Body", "blog", null, false);

        PostResult result = await service.CreateAsync(request, TestContext.Current.CancellationToken);

        PostValidationException ex = Assert.IsType<PostValidationException>(result.Value);
        Assert.True(ex.IsConflict);
        await dataAccess.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }

    [Fact]
    public async Task CreateAsync_MultipleInvalidFields_CollectsAllValidationErrorsWithoutInserting()
    {
        IPostDataAccess dataAccess = Substitute.For<IPostDataAccess>();
        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);

        CreatePostRequest invalid = new("BAD SLUG!", "", "", "", "unknown", "javascript:alert(1)", false);
        PostResult result = await service.CreateAsync(invalid, TestContext.Current.CancellationToken);

        PostValidationException ex = Assert.IsType<PostValidationException>(result.Value);
        InvalidPostException inner = Assert.IsType<InvalidPostException>(ex.InnerException);
        Assert.True(inner.Errors.ContainsKey("slug"));
        Assert.True(inner.Errors.ContainsKey("title"));
        Assert.True(inner.Errors.ContainsKey("summary"));
        Assert.True(inner.Errors.ContainsKey("bodyMarkdown"));
        Assert.True(inner.Errors.ContainsKey("category"));
        Assert.True(inner.Errors.ContainsKey("coverImageUrl"));
        await dataAccess.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }

    [Fact]
    public async Task GetBySlugAsync_MissingPost_ReturnsNotFoundValidationError()
    {
        IPostDataAccess dataAccess = Substitute.For<IPostDataAccess>();
        dataAccess.SelectBySlugAsync("does-not-exist", Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Post?>((Post?)null));

        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);
        PostResult result = await service.GetBySlugAsync("does-not-exist", TestContext.Current.CancellationToken);

        PostValidationException ex = Assert.IsType<PostValidationException>(result.Value);
        Assert.True(ex.IsNotFound);
    }

    [Fact]
    public async Task GetBySlugAsync_StorageThrows_ReturnsDependencyError()
    {
        IPostDataAccess dataAccess = Substitute.For<IPostDataAccess>();
        dataAccess.SelectBySlugAsync("hello-world", Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("DB unreachable"));

        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);
        PostResult result = await service.GetBySlugAsync("hello-world", TestContext.Current.CancellationToken);

        Assert.IsType<PostDependencyException>(result.Value);
    }
}
