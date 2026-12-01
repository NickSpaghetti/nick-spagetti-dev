using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NickSpaghetti.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261130203141_AddSoftDeleteAndAuditTimestamps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_projects_category",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "IX_projects_is_published_featured_order",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "IX_posts_category",
            table: "posts");

        migrationBuilder.DropIndex(
            name: "IX_posts_is_published_published_at",
            table: "posts");

        migrationBuilder.AddColumn<string>(
            name: "created_at",
            table: "tags",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "deleted_at",
            table: "tags",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "tags",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "updated_at",
            table: "tags",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "created_at",
            table: "projects",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "deleted_at",
            table: "projects",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "projects",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "updated_at",
            table: "projects",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "created_at",
            table: "posts",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "deleted_at",
            table: "posts",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_deleted",
            table: "posts",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "IX_tags_is_deleted",
            table: "tags",
            column: "is_deleted");

        migrationBuilder.CreateIndex(
            name: "IX_projects_is_deleted_category",
            table: "projects",
            columns: new[] { "is_deleted", "category" });

        migrationBuilder.CreateIndex(
            name: "IX_projects_is_deleted_is_published_featured_order",
            table: "projects",
            columns: new[] { "is_deleted", "is_published", "featured_order" });

        migrationBuilder.CreateIndex(
            name: "IX_posts_is_deleted_category",
            table: "posts",
            columns: new[] { "is_deleted", "category" });

        migrationBuilder.CreateIndex(
            name: "IX_posts_is_deleted_is_published_published_at",
            table: "posts",
            columns: new[] { "is_deleted", "is_published", "published_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_tags_is_deleted",
            table: "tags");

        migrationBuilder.DropIndex(
            name: "IX_projects_is_deleted_category",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "IX_projects_is_deleted_is_published_featured_order",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "IX_posts_is_deleted_category",
            table: "posts");

        migrationBuilder.DropIndex(
            name: "IX_posts_is_deleted_is_published_published_at",
            table: "posts");

        migrationBuilder.DropColumn(
            name: "created_at",
            table: "tags");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "tags");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "tags");

        migrationBuilder.DropColumn(
            name: "updated_at",
            table: "tags");

        migrationBuilder.DropColumn(
            name: "created_at",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "updated_at",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "created_at",
            table: "posts");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "posts");

        migrationBuilder.DropColumn(
            name: "is_deleted",
            table: "posts");

        migrationBuilder.CreateIndex(
            name: "IX_projects_category",
            table: "projects",
            column: "category");

        migrationBuilder.CreateIndex(
            name: "IX_projects_is_published_featured_order",
            table: "projects",
            columns: new[] { "is_published", "featured_order" });

        migrationBuilder.CreateIndex(
            name: "IX_posts_category",
            table: "posts",
            column: "category");

        migrationBuilder.CreateIndex(
            name: "IX_posts_is_published_published_at",
            table: "posts",
            columns: new[] { "is_published", "published_at" });
    }
}
