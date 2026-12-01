using Microsoft.Extensions.Logging.Abstractions;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;
using NickSpaghetti.Web.Services;
using Xunit;

namespace NickSpaghetti.Web.UnitTests;

public sealed class PostServiceTests
{
    [Fact]
    public async Task GetPublishedAsync_InvalidCategory_ReturnsPostValidationExceptionWithoutCallingDataAccess()
    {
        FakePostDataAccess dataAccess = new();
        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);

        PostListResult result = await service.GetPublishedAsync("invalid-category", cancellationToken: TestContext.Current.CancellationToken);

        PostValidationException ex = Assert.IsType<PostValidationException>(result.Value);
        InvalidPostException inner = Assert.IsType<InvalidPostException>(ex.InnerException);
        Assert.True(inner.Errors.ContainsKey("category"));
        Assert.Equal(0, dataAccess.CallCount);
    }

    [Fact]
    public async Task CreateAsync_MultipleInvalidFields_CollectsAllValidationErrorsInOneException()
    {
        FakePostDataAccess dataAccess = new();
        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);

        CreatePostRequest invalid = new("BAD SLUG!", "", "", "", "unknown", null, false);
        PostResult result = await service.CreateAsync(invalid, TestContext.Current.CancellationToken);

        PostValidationException ex = Assert.IsType<PostValidationException>(result.Value);
        InvalidPostException inner = Assert.IsType<InvalidPostException>(ex.InnerException);
        Assert.True(inner.Errors.ContainsKey("slug"));
        Assert.True(inner.Errors.ContainsKey("title"));
        Assert.True(inner.Errors.ContainsKey("summary"));
        Assert.True(inner.Errors.ContainsKey("bodyMarkdown"));
        Assert.True(inner.Errors.ContainsKey("category"));
        Assert.Equal(0, dataAccess.CallCount);
    }

    [Fact]
    public async Task GetBySlugAsync_MissingPost_ReturnsNotFoundPostException()
    {
        FakePostDataAccess dataAccess = new();
        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);

        PostResult result = await service.GetBySlugAsync("does-not-exist", TestContext.Current.CancellationToken);

        PostValidationException ex = Assert.IsType<PostValidationException>(result.Value);
        Assert.True(ex.IsNotFound);
        Assert.IsType<NotFoundPostException>(ex.InnerException);
    }

    [Fact]
    public async Task GetBySlugAsync_DataAccessThrows_ReturnsPostDependencyException()
    {
        FakePostDataAccess dataAccess = new() { ThrowOnCall = true };
        PostService service = new(dataAccess, TimeProvider.System, NullLogger<PostService>.Instance);

        PostResult result = await service.GetBySlugAsync("hello-world", TestContext.Current.CancellationToken);

        PostDependencyException ex = Assert.IsType<PostDependencyException>(result.Value);
        Assert.IsType<FailedPostStorageException>(ex.InnerException);
    }

    private sealed class FakePostDataAccess : IPostDataAccess
    {
        public int CallCount { get; private set; }
        public bool ThrowOnCall { get; init; }

        public ValueTask<IReadOnlyList<Post>> SelectAllAsync(CancellationToken cancellationToken = default) => Empty();
        public ValueTask<IReadOnlyList<Post>> SelectAdminAllPagedAsync(int limit, int offset, CancellationToken cancellationToken = default) => Empty();
        public ValueTask<IReadOnlyList<Post>> SelectAdminByStatusPagedAsync(int isPublished, int limit, int offset, CancellationToken cancellationToken = default) => Empty();
        public ValueTask<IReadOnlyList<Post>> SearchAdminAllPagedAsync(string likePattern, int limit, int offset, CancellationToken cancellationToken = default) => Empty();
        public ValueTask<IReadOnlyList<Post>> SearchAdminByStatusPagedAsync(int isPublished, string likePattern, int limit, int offset, CancellationToken cancellationToken = default) => Empty();
        public ValueTask<AdminPostCounts> SelectAdminStatusCountsAsync(CancellationToken cancellationToken = default) { CallCount++; return ValueTask.FromResult(new AdminPostCounts()); }
        public ValueTask<AdminPostCounts> SearchAdminStatusCountsAsync(string likePattern, CancellationToken cancellationToken = default) { CallCount++; return ValueTask.FromResult(new AdminPostCounts()); }
        public ValueTask<long> CountAdminAllAsync(CancellationToken cancellationToken = default) { CallCount++; return ValueTask.FromResult(0L); }
        public ValueTask<long> CountAdminByStatusAsync(int isPublished, CancellationToken cancellationToken = default) { CallCount++; return ValueTask.FromResult(0L); }
        public ValueTask<long> CountSearchAdminAllAsync(string likePattern, CancellationToken cancellationToken = default) { CallCount++; return ValueTask.FromResult(0L); }
        public ValueTask<long> CountSearchAdminByStatusAsync(int isPublished, string likePattern, CancellationToken cancellationToken = default) { CallCount++; return ValueTask.FromResult(0L); }
        public ValueTask<IReadOnlyList<Post>> SelectPublishedPagedAsync(int limit, int offset, CancellationToken cancellationToken = default) => Empty();
        public ValueTask<IReadOnlyList<Post>> SelectPublishedByCategoryPagedAsync(string category, int limit, int offset, CancellationToken cancellationToken = default) => Empty();
        public ValueTask<IReadOnlyList<Post>> SelectPublishedByTagPagedAsync(string tagSlug, int limit, int offset, CancellationToken cancellationToken = default) => Empty();
        public ValueTask<IReadOnlyList<Post>> SearchPublishedPagedAsync(string likePattern, int limit, int offset, CancellationToken cancellationToken = default) => Empty();
        public ValueTask<IReadOnlyList<Post>> SearchPublishedByCategoryPagedAsync(string category, string likePattern, int limit, int offset, CancellationToken cancellationToken = default) => Empty();
        public ValueTask<IReadOnlyList<Post>> SelectPublishedAsync(CancellationToken cancellationToken = default) => EmptyOrThrow();
        public ValueTask<IReadOnlyList<Post>> SelectPublishedByCategoryAsync(string category, CancellationToken cancellationToken = default) => EmptyOrThrow();
        public ValueTask<IReadOnlyList<Post>> SearchPublishedAsync(string likePattern, CancellationToken cancellationToken = default) => EmptyOrThrow();
        public ValueTask<IReadOnlyList<Post>> SearchPublishedByCategoryAsync(string category, string likePattern, CancellationToken cancellationToken = default) => EmptyOrThrow();

        private ValueTask<IReadOnlyList<Post>> Empty()
        {
            CallCount++;
            return ValueTask.FromResult<IReadOnlyList<Post>>([]);
        }

        private ValueTask<IReadOnlyList<Post>> EmptyOrThrow()
        {
            CallCount++;
            if (ThrowOnCall)
            {
                throw new InvalidOperationException("DB unreachable");
            }

            return ValueTask.FromResult<IReadOnlyList<Post>>([]);
        }

        public ValueTask<Post?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default)
        {
            CallCount++;
            if (ThrowOnCall)
            {
                throw new InvalidOperationException("DB unreachable");
            }

            return ValueTask.FromResult<Post?>(null);
        }

        public ValueTask<Post?> SelectByIdAsync(string id, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return ValueTask.FromResult<Post?>(null);
        }

        public ValueTask<int> InsertAsync(Post post, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return ValueTask.FromResult(1);
        }

        public ValueTask<int> UpdateAsync(Post post, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return ValueTask.FromResult(1);
        }

        public ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return ValueTask.FromResult(1);
        }
    }
}
