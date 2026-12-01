using System.Data.Common;
using Dapper;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.DataAccess;

public interface ITagDataAccess
{
    ValueTask<IReadOnlyList<Tag>> SelectAllAsync(CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<Tag>> SelectByPostIdAsync(string postId, CancellationToken cancellationToken = default);
    ValueTask<IReadOnlyList<PostTagMapping>> SelectAllPostTagMappingsAsync(CancellationToken cancellationToken = default);
    ValueTask<Tag?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default);
    ValueTask<Tag?> SelectByIdAsync(string id, CancellationToken cancellationToken = default);
    ValueTask<int> InsertAsync(Tag tag, CancellationToken cancellationToken = default);
    ValueTask<int> UpdateAsync(Tag tag, CancellationToken cancellationToken = default);
    ValueTask<int> DeletePostTagsAsync(string postId, CancellationToken cancellationToken = default);
    ValueTask<int> InsertPostTagAsync(string postId, string tagId, CancellationToken cancellationToken = default);
    ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default);
}

public sealed class TagDataAccess(IDbConnectionFactory connectionFactory) : ITagDataAccess
{
    public async ValueTask<IReadOnlyList<Tag>> SelectAllAsync(CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, name AS Name, slug AS Slug,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM tags
            WHERE is_deleted = 0
            ORDER BY name ASC
            """;
        IEnumerable<Tag> rows = await connection.QueryAsync<Tag>(sql).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Tag>> SelectByPostIdAsync(string postId, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT t.id AS Id, t.name AS Name, t.slug AS Slug,
                   t.created_at AS CreatedAt, t.updated_at AS UpdatedAt,
                   t.is_deleted AS IsDeleted, t.deleted_at AS DeletedAt
            FROM tags t
            INNER JOIN post_tags pt ON pt.tag_id = t.id
            WHERE pt.post_id = @PostId AND t.is_deleted = 0
            ORDER BY t.name ASC
            """;
        IEnumerable<Tag> rows = await connection.QueryAsync<Tag>(sql, new { PostId = postId }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<PostTagMapping>> SelectAllPostTagMappingsAsync(CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT pt.post_id AS PostId, t.name AS TagName
            FROM post_tags pt
            INNER JOIN tags t ON t.id = pt.tag_id
            WHERE t.is_deleted = 0
            ORDER BY t.name ASC
            """;
        IEnumerable<PostTagMapping> rows = await connection.QueryAsync<PostTagMapping>(sql).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<Tag?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, name AS Name, slug AS Slug,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM tags
            WHERE slug = @Slug AND is_deleted = 0
            LIMIT 1
            """;
        return await connection.QuerySingleOrDefaultAsync<Tag>(sql, new { Slug = slug }).ConfigureAwait(false);
    }

    public async ValueTask<Tag?> SelectByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, name AS Name, slug AS Slug,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM tags
            WHERE id = @Id AND is_deleted = 0
            LIMIT 1
            """;
        return await connection.QuerySingleOrDefaultAsync<Tag>(sql, new { Id = id }).ConfigureAwait(false);
    }

    public async ValueTask<int> InsertAsync(Tag tag, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            INSERT INTO tags (id, name, slug, created_at, updated_at, is_deleted, deleted_at)
            VALUES (@Id, @Name, @Slug, @CreatedAt, @UpdatedAt, @IsDeleted, @DeletedAt)
            """;
        return await connection.ExecuteAsync(sql, tag).ConfigureAwait(false);
    }

    public async ValueTask<int> UpdateAsync(Tag tag, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            UPDATE tags
            SET name = @Name, slug = @Slug, updated_at = @UpdatedAt
            WHERE id = @Id AND is_deleted = 0
            """;
        return await connection.ExecuteAsync(sql, tag).ConfigureAwait(false);
    }

    public async ValueTask<int> DeletePostTagsAsync(string postId, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = "DELETE FROM post_tags WHERE post_id = @PostId";
        return await connection.ExecuteAsync(sql, new { PostId = postId }).ConfigureAwait(false);
    }

    public async ValueTask<int> InsertPostTagAsync(string postId, string tagId, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = "INSERT OR IGNORE INTO post_tags (post_id, tag_id) VALUES (@PostId, @TagId)";
        return await connection.ExecuteAsync(sql, new { PostId = postId, TagId = tagId }).ConfigureAwait(false);
    }

    public async ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            UPDATE tags
            SET is_deleted = 1, deleted_at = @DeletedAt, updated_at = @DeletedAt
            WHERE id = @Id AND is_deleted = 0
            """;
        return await connection.ExecuteAsync(sql, new { Id = id, DeletedAt = deletedAtUtc }).ConfigureAwait(false);
    }
}
