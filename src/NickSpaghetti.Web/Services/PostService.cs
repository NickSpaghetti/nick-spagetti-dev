using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

public static class PostCategories
{
    public static readonly (string Slug, string Label)[] All =
    [
        ("devlog", "devlog"),
        ("blog", "blog"),
        ("homelab", "homelab"),
        ("electronics", "electronics"),
        ("game-development", "game development"),
        ("iot", "IoT"),
    ];

    public static bool IsValid(ReadOnlySpan<char> category)
    {
        foreach ((string slug, _) in All)
        {
            if (category.Equals(slug, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static string Label(string slug)
    {
        foreach ((string s, string label) in All)
        {
            if (string.Equals(s, slug, StringComparison.Ordinal))
            {
                return label;
            }
        }

        return slug;
    }
}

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

public sealed partial class PostService(
    IPostDataAccess dataAccess,
    TimeProvider timeProvider,
    ILogger<PostService> logger) : IPostService
{
    public ValueTask<PagedPostListResult> GetAdminPagedAsync(
        string? searchQuery,
        string? status = null,
        int page = 1,
        int pageSize = 10,
        long? knownTotalCount = null,
        CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidateSearchQuery(searchQuery);
            int? isPublished = ParseAndValidateStatus(status);

            int safePage = Math.Max(1, page);
            int safeSize = Math.Clamp(pageSize, 1, 50);
            string? likePattern = string.IsNullOrWhiteSpace(searchQuery) ? null : $"%{searchQuery.Trim()}%";
            int offset = (safePage - 1) * safeSize;

            long totalCount = knownTotalCount ?? await dataAccess.CountAdminAsync(likePattern, isPublished, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<Post> items = await dataAccess.SelectAdminPagedAsync(likePattern, isPublished, safeSize, offset, cancellationToken).ConfigureAwait(false);
            bool hasMore = offset + items.Count < totalCount;
            return new PagedPosts(items, safePage, safeSize, totalCount, hasMore);
        }, "admin-paged");

    public async ValueTask<(long All, long Drafts, long Published)> GetAdminStatusCountsAsync(
        string? searchQuery,
        CancellationToken cancellationToken = default)
    {
        try
        {
            ValidateSearchQuery(searchQuery);
            string? likePattern = string.IsNullOrWhiteSpace(searchQuery) ? null : $"%{searchQuery.Trim()}%";
            AdminPostCounts counts = await dataAccess.SelectAdminStatusCountsAsync(likePattern, cancellationToken).ConfigureAwait(false);
            return (counts.All, counts.Drafts, counts.Published);
        }
        catch (Models.Exceptions.DomainException)
        {
            return (0, 0, 0);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPostOperationFailed(logger, ex, "admin-counts");
            return (0, 0, 0);
        }
    }

    public ValueTask<PagedPostListResult> GetPublishedPagedAsync(
        string? category,
        string? searchQuery,
        int page = 1,
        int pageSize = 9,
        string? tag = null,
        CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            string? normalizedTag = string.IsNullOrWhiteSpace(tag) ? null : TagService.ToSlug(tag);
            ValidateCategoryFilter(normalizedCategory);
            ValidateSearchQuery(searchQuery);

            int safePage = Math.Max(1, page);
            int safeSize = Math.Clamp(pageSize, 1, 50);
            string? trimmedQuery = string.IsNullOrWhiteSpace(searchQuery) ? null : searchQuery.Trim();
            int offset = (safePage - 1) * safeSize;

            IReadOnlyList<Post> fetched = !string.IsNullOrWhiteSpace(normalizedTag)
                ? await dataAccess.SelectPublishedByTagPagedAsync(normalizedTag, safeSize + 1, offset, cancellationToken).ConfigureAwait(false)
                : trimmedQuery is null
                    ? await dataAccess.SelectPublishedPagedAsync(normalizedCategory, safeSize + 1, offset, cancellationToken).ConfigureAwait(false)
                    : await dataAccess.SearchPublishedPagedAsync(normalizedCategory, $"%{trimmedQuery}%", safeSize + 1, offset, cancellationToken).ConfigureAwait(false);

            bool hasMore = fetched.Count > safeSize;
            IReadOnlyList<Post> items = hasMore ? fetched.Take(safeSize).ToList() : fetched;
            return new PagedPosts(items, safePage, safeSize, -1, hasMore);
        }, tag ?? category ?? "all");

    public ValueTask<PostListResult> GetAllAsync(CancellationToken cancellationToken = default) =>
        TryCatch(() => dataAccess.SelectAllAsync(cancellationToken), "admin-all");

    public ValueTask<PostListResult> GetPublishedAsync(
        string? category,
        string? searchQuery = null,
        CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            string? normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
            ValidateCategoryFilter(normalizedCategory);
            ValidateSearchQuery(searchQuery);

            string? trimmedQuery = string.IsNullOrWhiteSpace(searchQuery) ? null : searchQuery.Trim();
            return trimmedQuery is null
                ? await dataAccess.SelectPublishedAsync(normalizedCategory, cancellationToken).ConfigureAwait(false)
                : await dataAccess.SearchPublishedAsync(normalizedCategory, $"%{trimmedQuery}%", cancellationToken).ConfigureAwait(false);
        }, category ?? "all");

    public ValueTask<PostResult> GetBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidateSlugLookup(slug);
            Post? post = await dataAccess.SelectBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
            ValidatePostFound(post, slug);
            return post!;
        }, slug);

    public ValueTask<PostResult> GetByIdAsync(string id, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidatePostId(id);
            Post? post = await dataAccess.SelectByIdAsync(id, cancellationToken).ConfigureAwait(false);
            ValidatePostFound(post, id);
            return post!;
        }, id);

    public ValueTask<PostResult> CreateAsync(CreatePostRequest request, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidatePostRequest(request, out string slug, out string category);
            string now = timeProvider.GetUtcNow().ToString("O");
            Post post = new()
            {
                Id = NanoId.NewId(),
                Slug = slug,
                Title = request.Title.Trim(),
                Summary = request.Summary.Trim(),
                BodyMarkdown = request.BodyMarkdown,
                Category = category,
                CoverImageUrl = string.IsNullOrWhiteSpace(request.CoverImageUrl) ? null : request.CoverImageUrl.Trim(),
                PublishedAt = request.IsPublished ? now : null,
                CreatedAt = now,
                UpdatedAt = now,
                IsPublished = request.IsPublished ? 1 : 0,
                IsDeleted = 0,
                DeletedAt = null,
            };

            await dataAccess.InsertAsync(post, cancellationToken).ConfigureAwait(false);
            return post;
        }, request.Slug);

    public ValueTask<PostResult> UpdateAsync(string id, CreatePostRequest request, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidatePostId(id);
            ValidatePostRequest(request, out string slug, out string category);

            Post? existing = await dataAccess.SelectByIdAsync(id, cancellationToken).ConfigureAwait(false);
            ValidatePostFound(existing, id);

            string now = timeProvider.GetUtcNow().ToString("O");
            Post updated = existing! with
            {
                Slug = slug,
                Title = request.Title.Trim(),
                Summary = request.Summary.Trim(),
                BodyMarkdown = request.BodyMarkdown,
                Category = category,
                CoverImageUrl = string.IsNullOrWhiteSpace(request.CoverImageUrl) ? null : request.CoverImageUrl.Trim(),
                PublishedAt = request.IsPublished ? (existing.PublishedAt ?? now) : null,
                UpdatedAt = now,
                IsPublished = request.IsPublished ? 1 : 0,
            };

            int affected = await dataAccess.UpdateAsync(updated, cancellationToken).ConfigureAwait(false);
            ValidateRowAffected(affected, id);
            return updated;
        }, id);

    public ValueTask<DeletePostResult> DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        TryCatch(async () =>
        {
            ValidatePostId(id);
            string deletedAtUtc = timeProvider.GetUtcNow().ToString("O");
            int affected = await dataAccess.SoftDeleteByIdAsync(id, deletedAtUtc, cancellationToken).ConfigureAwait(false);
            ValidateRowAffected(affected, id);
            return new DeletedResult(id);
        }, id);
}
