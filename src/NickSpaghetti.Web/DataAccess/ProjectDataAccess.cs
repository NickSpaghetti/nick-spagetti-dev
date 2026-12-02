using System.Data.Common;
using Dapper;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.DataAccess;

public sealed class ProjectDataAccess(IDbConnectionFactory connectionFactory) : IProjectDataAccess
{
    public async ValueTask<IReadOnlyList<Project>> SelectAllAsync(CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, name AS Name, tagline AS Tagline,
                   repo_url AS RepoUrl, live_url AS LiveUrl, category AS Category,
                   tech_tags_json AS TechTagsJson, featured_order AS FeaturedOrder,
                   cover_image_url AS CoverImageUrl, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM projects
            WHERE is_deleted = 0
            ORDER BY featured_order ASC, name ASC
            """;
        IEnumerable<Project> rows = await connection.QueryAsync<Project>(sql).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Project>> SelectAllForExportAsync(CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, name AS Name, tagline AS Tagline,
                   description_markdown AS DescriptionMarkdown, repo_url AS RepoUrl,
                   live_url AS LiveUrl, category AS Category,
                   tech_tags_json AS TechTagsJson, featured_order AS FeaturedOrder,
                   cover_image_url AS CoverImageUrl, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM projects
            WHERE is_deleted = 0
            ORDER BY featured_order ASC, name ASC
            """;
        IEnumerable<Project> rows = await connection.QueryAsync<Project>(sql).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Project>> SelectPublishedAsync(CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, name AS Name, tagline AS Tagline,
                   description_markdown AS DescriptionMarkdown, repo_url AS RepoUrl,
                   live_url AS LiveUrl, category AS Category, tech_tags_json AS TechTagsJson,
                   featured_order AS FeaturedOrder, cover_image_url AS CoverImageUrl,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM projects
            WHERE is_deleted = 0 AND is_published = 1
            ORDER BY featured_order ASC, name ASC
            """;
        IEnumerable<Project> rows = await connection.QueryAsync<Project>(sql).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Project>> SelectPublishedByCategoryAsync(string category, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, name AS Name, tagline AS Tagline,
                   description_markdown AS DescriptionMarkdown, repo_url AS RepoUrl,
                   live_url AS LiveUrl, category AS Category, tech_tags_json AS TechTagsJson,
                   featured_order AS FeaturedOrder, cover_image_url AS CoverImageUrl,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM projects
            WHERE is_deleted = 0 AND is_published = 1 AND category = @Category
            ORDER BY featured_order ASC, name ASC
            """;
        IEnumerable<Project> rows = await connection.QueryAsync<Project>(sql, new { Category = category }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Project>> SelectPublishedPagedAsync(int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, name AS Name, tagline AS Tagline,
                   repo_url AS RepoUrl, live_url AS LiveUrl, category AS Category,
                   tech_tags_json AS TechTagsJson, featured_order AS FeaturedOrder,
                   cover_image_url AS CoverImageUrl, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM projects
            WHERE is_deleted = 0 AND is_published = 1
            ORDER BY featured_order ASC, name ASC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Project> rows = await connection.QueryAsync<Project>(sql, new { Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<IReadOnlyList<Project>> SelectPublishedByCategoryPagedAsync(string category, int limit, int offset, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, name AS Name, tagline AS Tagline,
                   repo_url AS RepoUrl, live_url AS LiveUrl, category AS Category,
                   tech_tags_json AS TechTagsJson, featured_order AS FeaturedOrder,
                   cover_image_url AS CoverImageUrl, created_at AS CreatedAt,
                   updated_at AS UpdatedAt, is_published AS IsPublished,
                   is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM projects
            WHERE is_deleted = 0 AND is_published = 1 AND category = @Category
            ORDER BY featured_order ASC, name ASC
            LIMIT @Limit OFFSET @Offset
            """;
        IEnumerable<Project> rows = await connection.QueryAsync<Project>(sql, new { Category = category, Limit = limit, Offset = offset }).ConfigureAwait(false);
        return rows.AsList();
    }

    public async ValueTask<Project?> SelectBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, name AS Name, tagline AS Tagline,
                   description_markdown AS DescriptionMarkdown, repo_url AS RepoUrl,
                   live_url AS LiveUrl, category AS Category, tech_tags_json AS TechTagsJson,
                   featured_order AS FeaturedOrder, cover_image_url AS CoverImageUrl,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM projects
            WHERE is_deleted = 0 AND slug = @Slug
            LIMIT 1
            """;
        return await connection.QuerySingleOrDefaultAsync<Project>(sql, new { Slug = slug }).ConfigureAwait(false);
    }

    public async ValueTask<Project?> SelectByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            SELECT id AS Id, slug AS Slug, name AS Name, tagline AS Tagline,
                   description_markdown AS DescriptionMarkdown, repo_url AS RepoUrl,
                   live_url AS LiveUrl, category AS Category, tech_tags_json AS TechTagsJson,
                   featured_order AS FeaturedOrder, cover_image_url AS CoverImageUrl,
                   created_at AS CreatedAt, updated_at AS UpdatedAt,
                   is_published AS IsPublished, is_deleted AS IsDeleted, deleted_at AS DeletedAt
            FROM projects
            WHERE is_deleted = 0 AND id = @Id
            LIMIT 1
            """;
        return await connection.QuerySingleOrDefaultAsync<Project>(sql, new { Id = id }).ConfigureAwait(false);
    }

    public async ValueTask<int> InsertAsync(Project project, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            INSERT INTO projects (id, slug, name, tagline, description_markdown, repo_url, live_url, category, tech_tags_json, featured_order, cover_image_url, created_at, updated_at, is_published, is_deleted, deleted_at)
            VALUES (@Id, @Slug, @Name, @Tagline, @DescriptionMarkdown, @RepoUrl, @LiveUrl, @Category, @TechTagsJson, @FeaturedOrder, @CoverImageUrl, @CreatedAt, @UpdatedAt, @IsPublished, @IsDeleted, @DeletedAt)
            """;
        return await connection.ExecuteAsync(sql, project).ConfigureAwait(false);
    }

    public async ValueTask<int> UpdateAsync(Project project, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            UPDATE projects
            SET slug = @Slug, name = @Name, tagline = @Tagline, description_markdown = @DescriptionMarkdown,
                repo_url = @RepoUrl, live_url = @LiveUrl, category = @Category, tech_tags_json = @TechTagsJson,
                featured_order = @FeaturedOrder, cover_image_url = @CoverImageUrl,
                updated_at = @UpdatedAt, is_published = @IsPublished
            WHERE id = @Id AND is_deleted = 0
            """;
        return await connection.ExecuteAsync(sql, project).ConfigureAwait(false);
    }

    public async ValueTask<int> SoftDeleteByIdAsync(string id, string deletedAtUtc, CancellationToken cancellationToken = default)
    {
        await using DbConnection connection = await connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        const string sql = """
            UPDATE projects
            SET is_deleted = 1, deleted_at = @DeletedAt, updated_at = @DeletedAt
            WHERE id = @Id AND is_deleted = 0
            """;
        return await connection.ExecuteAsync(sql, new { Id = id, DeletedAt = deletedAtUtc }).ConfigureAwait(false);
    }
}
