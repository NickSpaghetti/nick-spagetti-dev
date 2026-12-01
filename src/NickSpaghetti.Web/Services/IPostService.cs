using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public interface IPostService
{
    ValueTask<PagedPostListResult> GetAdminPagedAsync(string? searchQuery, string? status = null, int page = 1, int pageSize = 10, long? knownTotalCount = null, CancellationToken cancellationToken = default);
    ValueTask<(long All, long Drafts, long Published)> GetAdminStatusCountsAsync(string? searchQuery, CancellationToken cancellationToken = default);
    ValueTask<PagedPostListResult> GetPublishedPagedAsync(string? category, string? searchQuery, int page = 1, int pageSize = 9, string? tag = null, CancellationToken cancellationToken = default);
    ValueTask<PostListResult> GetAllAsync(CancellationToken cancellationToken = default);
    ValueTask<PostListResult> GetPublishedAsync(string? category, string? searchQuery = null, CancellationToken cancellationToken = default);
    ValueTask<PostResult> GetBySlugAsync(string slug, CancellationToken cancellationToken = default);
    ValueTask<PostResult> GetByIdAsync(string id, CancellationToken cancellationToken = default);
    ValueTask<PostResult> CreateAsync(CreatePostRequest request, CancellationToken cancellationToken = default);
    ValueTask<PostResult> UpdateAsync(string id, CreatePostRequest request, CancellationToken cancellationToken = default);
    ValueTask<DeletePostResult> DeleteAsync(string id, CancellationToken cancellationToken = default);
}
