using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.DataAccess;

public interface IPostDataAccess
{
    ValueTask<IReadOnlyList<Post>> SelectAllAsync(CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SelectAdminAllPagedAsync(int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SelectAdminByStatusPagedAsync(int isPublished, int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SearchAdminAllPagedAsync(string likePattern, int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SearchAdminByStatusPagedAsync(int isPublished, string likePattern, int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<AdminPostCounts> SelectAdminStatusCountsAsync(CancellationToken cancellationToken = default);
    ValueTask<AdminPostCounts> SearchAdminStatusCountsAsync(string likePattern, CancellationToken cancellationToken = default);
    ValueTask<long> CountAdminAllAsync(CancellationToken cancellationToken = default);
    ValueTask<long> CountAdminByStatusAsync(int isPublished, CancellationToken cancellationToken = default);
    ValueTask<long> CountSearchAdminAllAsync(string likePattern, CancellationToken cancellationToken = default);
    ValueTask<long> CountSearchAdminByStatusAsync(int isPublished, string likePattern, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SelectPublishedAsync(CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SelectPublishedByCategoryAsync(string category, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SelectPublishedPagedAsync(int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SelectPublishedByCategoryPagedAsync(string category, int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SelectPublishedByTagPagedAsync(string tagSlug, int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SearchPublishedAsync(string likePattern, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SearchPublishedByCategoryAsync(string category, string likePattern, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SearchPublishedPagedAsync(string likePattern, int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Post>> SearchPublishedByCategoryPagedAsync(string category, string likePattern, int limit, int offset, CancellationToken cancellationToken = default);
    ValueTask<Post?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default);
    ValueTask<Post?> SelectByIdAsync(string id, CancellationToken cancellationToken = default);
    ValueTask<int> InsertAsync(Post post, CancellationToken cancellationToken = default);
    ValueTask<int> UpdateAsync(Post post, CancellationToken cancellationToken = default);
    ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default);
}
