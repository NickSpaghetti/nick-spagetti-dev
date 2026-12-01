using Microsoft.Extensions.Logging;
using NickSpaghetti.Web.DataAccess;
using NickSpaghetti.Web.Dtos;
using NickSpaghetti.Web.Models;
using NickSpaghetti.Web.Models.Exceptions;
using NickSpaghetti.Web.Models.Results;

namespace NickSpaghetti.Web.Services;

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

            long totalCount = knownTotalCount ?? await CountAdminFilteredAsync(likePattern, isPublished, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<Post> items = await SelectAdminFilteredPagedAsync(likePattern, isPublished, safeSize, offset, cancellationToken).ConfigureAwait(false);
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
            AdminPostCounts counts = likePattern is null
                ? await dataAccess.SelectAdminStatusCountsAsync(cancellationToken).ConfigureAwait(false)
                : await dataAccess.SearchAdminStatusCountsAsync(likePattern, cancellationToken).ConfigureAwait(false);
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

            IReadOnlyList<Post> fetched = await SelectPublishedFilteredPagedAsync(
                normalizedCategory,
                trimmedQuery,
                normalizedTag,
                safeSize + 1,
                offset,
                cancellationToken).ConfigureAwait(false);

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
            return (normalizedCategory, trimmedQuery) switch
            {
                (null, null) => await dataAccess.SelectPublishedAsync(cancellationToken).ConfigureAwait(false),
                (not null, null) => await dataAccess.SelectPublishedByCategoryAsync(normalizedCategory, cancellationToken).ConfigureAwait(false),
                (null, not null) => await dataAccess.SearchPublishedAsync($"%{trimmedQuery}%", cancellationToken).ConfigureAwait(false),
                (not null, not null) => await dataAccess.SearchPublishedByCategoryAsync(normalizedCategory, $"%{trimmedQuery}%", cancellationToken).ConfigureAwait(false),
            };
        }, category ?? "all");

    private ValueTask<long> CountAdminFilteredAsync(string? likePattern, int? isPublished, CancellationToken cancellationToken) =>
        (likePattern, isPublished) switch
        {
            (null, null) => dataAccess.CountAdminAllAsync(cancellationToken),
            (null, not null) => dataAccess.CountAdminByStatusAsync(isPublished.Value, cancellationToken),
            (not null, null) => dataAccess.CountSearchAdminAllAsync(likePattern, cancellationToken),
            (not null, not null) => dataAccess.CountSearchAdminByStatusAsync(isPublished.Value, likePattern, cancellationToken),
        };

    private ValueTask<IReadOnlyList<Post>> SelectAdminFilteredPagedAsync(string? likePattern, int? isPublished, int limit, int offset, CancellationToken cancellationToken) =>
        (likePattern, isPublished) switch
        {
            (null, null) => dataAccess.SelectAdminAllPagedAsync(limit, offset, cancellationToken),
            (null, not null) => dataAccess.SelectAdminByStatusPagedAsync(isPublished.Value, limit, offset, cancellationToken),
            (not null, null) => dataAccess.SearchAdminAllPagedAsync(likePattern, limit, offset, cancellationToken),
            (not null, not null) => dataAccess.SearchAdminByStatusPagedAsync(isPublished.Value, likePattern, limit, offset, cancellationToken),
        };

    private ValueTask<IReadOnlyList<Post>> SelectPublishedFilteredPagedAsync(
        string? category,
        string? trimmedQuery,
        string? normalizedTag,
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(normalizedTag))
        {
            return dataAccess.SelectPublishedByTagPagedAsync(normalizedTag, limit, offset, cancellationToken);
        }

        return (category, trimmedQuery) switch
        {
            (null, null) => dataAccess.SelectPublishedPagedAsync(limit, offset, cancellationToken),
            (not null, null) => dataAccess.SelectPublishedByCategoryPagedAsync(category, limit, offset, cancellationToken),
            (null, not null) => dataAccess.SearchPublishedPagedAsync($"%{trimmedQuery}%", limit, offset, cancellationToken),
            (not null, not null) => dataAccess.SearchPublishedByCategoryPagedAsync(category, $"%{trimmedQuery}%", limit, offset, cancellationToken),
        };
    }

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
            Post? duplicate = await dataAccess.SelectBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
            if (duplicate is not null)
            {
                throw new AlreadyExistsPostException(slug);
            }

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
