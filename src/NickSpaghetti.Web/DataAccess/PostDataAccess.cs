using System.Data.Common;
using Dapper;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.DataAccess;

public sealed class PostDataAccess(IDbConnectionFactory connectionFactory) : IPostDataAccess
{
    public async ValueTask<IReadOnlyList<Post>> SelectAllAsync(CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   body_markdown AS BodyMarkdown, category AS Category,
                   cover_image_url AS CoverImageUrl, published_at AS PublishedAt,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0
            ORDER BY updated_at DESC
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SelectAdminAllPagedAsync(int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   category AS Category, cover_image_url AS CoverImageUrl,
                   published_at AS PublishedAt, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0
            ORDER BY updated_at DESC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SelectAdminByStatusPagedAsync(int isPublished, int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   category AS Category, cover_image_url AS CoverImageUrl,
                   published_at AS PublishedAt, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = @IsPublished
            ORDER BY updated_at DESC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { IsPublished = isPublished, Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SearchAdminAllPagedAsync(string likePattern, int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   category AS Category, cover_image_url AS CoverImageUrl,
                   published_at AS PublishedAt, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND (title LIKE @Pattern OR slug LIKE @Pattern OR summary LIKE @Pattern)
            ORDER BY updated_at DESC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { Pattern = likePattern, Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SearchAdminByStatusPagedAsync(int isPublished, string likePattern, int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   category AS Category, cover_image_url AS CoverImageUrl,
                   published_at AS PublishedAt, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = @IsPublished AND (title LIKE @Pattern OR slug LIKE @Pattern OR summary LIKE @Pattern)
            ORDER BY updated_at DESC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { IsPublished = isPublished, Pattern = likePattern, Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<AdminPostCounts> SelectAdminStatusCountsAsync(CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT COALESCE(SUM(CASE WHEN is_published = 0 THEN 1 ELSE 0 END), 0) AS Drafts,
                   COALESCE(SUM(CASE WHEN is_published = 1 THEN 1 ELSE 0 END), 0) AS Published
            FROM posts
            WHERE is_deleted = 0
            """;
        return await connection.QuerySingleAsync<AdminPostCounts>(sql).ConfigureAwait(false);
    }

    public async ValueTask<AdminPostCounts> SearchAdminStatusCountsAsync(string likePattern, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT COALESCE(SUM(CASE WHEN is_published = 0 THEN 1 ELSE 0 END), 0) AS Drafts,
                   COALESCE(SUM(CASE WHEN is_published = 1 THEN 1 ELSE 0 END), 0) AS Published
            FROM posts
            WHERE is_deleted = 0 AND (title LIKE @Pattern OR slug LIKE @Pattern OR summary LIKE @Pattern)
            """;
        return await connection.QuerySingleAsync<AdminPostCounts>(sql, new { Pattern = likePattern }).ConfigureAwait(false);
    }

    public async ValueTask<long> CountAdminAllAsync(CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        const string sql = "SELECT COUNT(*) FROM posts WHERE is_deleted = 0";
        return await connection.ExecuteScalarAsync<long>(sql).ConfigureAwait(false);
    }

    public async ValueTask<long> CountAdminByStatusAsync(int isPublished, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        const string sql = "SELECT COUNT(*) FROM posts WHERE is_deleted = 0 AND is_published = @IsPublished";
        return await connection.ExecuteScalarAsync<long>(sql, new { IsPublished = isPublished }).ConfigureAwait(false);
    }

    public async ValueTask<long> CountSearchAdminAllAsync(string likePattern, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        const string sql = "SELECT COUNT(*) FROM posts WHERE is_deleted = 0 AND (title LIKE @Pattern OR slug LIKE @Pattern OR summary LIKE @Pattern)";
        return await connection.ExecuteScalarAsync<long>(sql, new { Pattern = likePattern }).ConfigureAwait(false);
    }

    public async ValueTask<long> CountSearchAdminByStatusAsync(int isPublished, string likePattern, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        const string sql = "SELECT COUNT(*) FROM posts WHERE is_deleted = 0 AND is_published = @IsPublished AND (title LIKE @Pattern OR slug LIKE @Pattern OR summary LIKE @Pattern)";
        return await connection.ExecuteScalarAsync<long>(sql, new { IsPublished = isPublished, Pattern = likePattern }).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<Post>> SelectPublishedAsync(CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   body_markdown AS BodyMarkdown, category AS Category,
                   cover_image_url AS CoverImageUrl, published_at AS PublishedAt,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = 1
            ORDER BY published_at DESC
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SelectPublishedByCategoryAsync(string category, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   body_markdown AS BodyMarkdown, category AS Category,
                   cover_image_url AS CoverImageUrl, published_at AS PublishedAt,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = 1 AND category = @Category
            ORDER BY published_at DESC
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { Category = category }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SelectPublishedPagedAsync(int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   category AS Category, cover_image_url AS CoverImageUrl,
                   published_at AS PublishedAt, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = 1
            ORDER BY published_at DESC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SelectPublishedByCategoryPagedAsync(string category, int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   category AS Category, cover_image_url AS CoverImageUrl,
                   published_at AS PublishedAt, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = 1 AND category = @Category
            ORDER BY published_at DESC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { Category = category, Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SelectPublishedByTagPagedAsync(string tagSlug, int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT p.id AS Id, p.slug AS Slug, p.title AS Title, p.summary AS Summary,
                   p.category AS Category, p.cover_image_url AS CoverImageUrl,
                   p.published_at AS PublishedAt, p.created_at AS CreatedAt,
                   p.updated_at AS UpdatedAt, p.is_published AS IsPublished,
                   p.is_deleted AS IsDeleted, p.deleted_at AS DeletedAt
            FROM posts p
            INNER JOIN post_tags pt ON pt.post_id = p.id
            INNER JOIN tags t ON t.id = pt.tag_id
            WHERE p.is_deleted = 0 AND p.is_published = 1 AND t.is_deleted = 0 AND t.slug = @TagSlug
            ORDER BY p.published_at DESC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { TagSlug = tagSlug, Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SearchPublishedAsync(string likePattern, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   body_markdown AS BodyMarkdown, category AS Category,
                   cover_image_url AS CoverImageUrl, published_at AS PublishedAt,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = 1 AND (title LIKE @Pattern OR summary LIKE @Pattern)
            ORDER BY published_at DESC
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { Pattern = likePattern }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SearchPublishedByCategoryAsync(string category, string likePattern, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   body_markdown AS BodyMarkdown, category AS Category,
                   cover_image_url AS CoverImageUrl, published_at AS PublishedAt,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = 1 AND category = @Category AND (title LIKE @Pattern OR summary LIKE @Pattern)
            ORDER BY published_at DESC
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { Category = category, Pattern = likePattern }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SearchPublishedPagedAsync(string likePattern, int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   category AS Category, cover_image_url AS CoverImageUrl,
                   published_at AS PublishedAt, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = 1 AND (title LIKE @Pattern OR summary LIKE @Pattern)
            ORDER BY published_at DESC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { Pattern = likePattern, Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Post>> SearchPublishedByCategoryPagedAsync(string category, string likePattern, int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   category AS Category, cover_image_url AS CoverImageUrl,
                   published_at AS PublishedAt, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND is_published = 1 AND category = @Category AND (title LIKE @Pattern OR summary LIKE @Pattern)
            ORDER BY published_at DESC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Post> rows = await connection.QueryAsync<Post>(sql, new { Category = category, Pattern = likePattern, Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<Post?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   body_markdown AS BodyMarkdown, category AS Category,
                   cover_image_url AS CoverImageUrl, published_at AS PublishedAt,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND slug = @Slug
            LIMIT 1
            """;
        return await connection.QuerySingleOrDefaultAsync<Post>(sql, new { Slug = slug }).ConfigureAwait(false);
    }

    public async ValueTask<Post?> SelectByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, title AS Title, summary AS Summary,
                   body_markdown AS BodyMarkdown, category AS Category,
                   cover_image_url AS CoverImageUrl, published_at AS PublishedAt,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM posts
            WHERE is_deleted = 0 AND id = @Id
            LIMIT 1
            """;
        return await connection.QuerySingleOrDefaultAsync<Post>(sql, new { Id = id }).ConfigureAwait(false);
    }

    public async ValueTask<int> InsertAsync(Post post, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            INSERT INTO posts (id, slug, title, summary, body_markdown, category, cover_image_url, published_at, created_at, updated_at, is_published, is_deleted, deleted_at)
            VALUES (@Id, @Slug, @Title, @Summary, @BodyMarkdown, @Category, @CoverImageUrl, @PublishedAt, @CreatedAt, @UpdatedAt, @IsPublished, @IsDeleted, @DeletedAt)
            """;
        return await connection.ExecuteAsync(sql, post).ConfigureAwait(false);
    }

    public async ValueTask<int> UpdateAsync(Post post, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            UPDATE posts
            SET slug = @Slug, title = @Title, summary = @Summary, body_markdown = @BodyMarkdown,
                category = @Category, cover_image_url = @CoverImageUrl, published_at = @PublishedAt,
                updated_at = @UpdatedAt, is_published = @IsPublished
            WHERE id = @Id AND is_deleted = 0
            """;
        return await connection.ExecuteAsync(sql, post).ConfigureAwait(false);
    }

    public async ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            UPDATE posts
            SET is_deleted = 1, deleted_at = @DeletedAt, updated_at = @DeletedAt
            WHERE id = @Id AND is_deleted = 0
            """;
        return await connection.ExecuteAsync(sql, new { Id = id, DeletedAt = deletedAtUtc }).ConfigureAwait(false);
    }
}
