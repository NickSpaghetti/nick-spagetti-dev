using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NickSpaghetti.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261130235812_AddCompositePerformanceIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_projects_is_deleted_is_published_featured_order",
            table: "projects");

        migrationBuilder.CreateIndex(
            name: "IX_projects_is_deleted_is_published_category_featured_order_name",
            table: "projects",
            columns: new[] { "is_deleted", "is_published", "category", "featured_order", "name" });

        migrationBuilder.CreateIndex(
            name: "IX_projects_is_deleted_is_published_featured_order_name",
            table: "projects",
            columns: new[] { "is_deleted", "is_published", "featured_order", "name" });

        migrationBuilder.CreateIndex(
            name: "IX_posts_is_deleted_is_published_category_published_at",
            table: "posts",
            columns: new[] { "is_deleted", "is_published", "category", "published_at" });

        migrationBuilder.CreateIndex(
            name: "IX_posts_is_deleted_is_published_updated_at",
            table: "posts",
            columns: new[] { "is_deleted", "is_published", "updated_at" });

        migrationBuilder.CreateIndex(
            name: "IX_posts_is_deleted_updated_at",
            table: "posts",
            columns: new[] { "is_deleted", "updated_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_projects_is_deleted_is_published_category_featured_order_name",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "IX_projects_is_deleted_is_published_featured_order_name",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "IX_posts_is_deleted_is_published_category_published_at",
            table: "posts");

        migrationBuilder.DropIndex(
            name: "IX_posts_is_deleted_is_published_updated_at",
            table: "posts");

        migrationBuilder.DropIndex(
            name: "IX_posts_is_deleted_updated_at",
            table: "posts");

        migrationBuilder.CreateIndex(
            name: "IX_projects_is_deleted_is_published_featured_order",
            table: "projects",
            columns: new[] { "is_deleted", "is_published", "featured_order" });
    }
}
