using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NickSpaghetti.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261130193511_InitialSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "posts",
            columns: table => new
            {
                id = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                slug = table.Column<string>(type: "TEXT", nullable: false),
                title = table.Column<string>(type: "TEXT", nullable: false),
                summary = table.Column<string>(type: "TEXT", nullable: false),
                body_markdown = table.Column<string>(type: "TEXT", nullable: false),
                category = table.Column<string>(type: "TEXT", nullable: false),
                cover_image_url = table.Column<string>(type: "TEXT", nullable: true),
                published_at = table.Column<string>(type: "TEXT", nullable: true),
                updated_at = table.Column<string>(type: "TEXT", nullable: false),
                is_published = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_posts", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "projects",
            columns: table => new
            {
                id = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                slug = table.Column<string>(type: "TEXT", nullable: false),
                name = table.Column<string>(type: "TEXT", nullable: false),
                tagline = table.Column<string>(type: "TEXT", nullable: false),
                description_markdown = table.Column<string>(type: "TEXT", nullable: false),
                repo_url = table.Column<string>(type: "TEXT", nullable: true),
                live_url = table.Column<string>(type: "TEXT", nullable: true),
                category = table.Column<string>(type: "TEXT", nullable: false),
                tech_tags_json = table.Column<string>(type: "TEXT", nullable: false),
                featured_order = table.Column<int>(type: "INTEGER", nullable: false),
                cover_image_url = table.Column<string>(type: "TEXT", nullable: true),
                is_published = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_projects", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "tags",
            columns: table => new
            {
                id = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                name = table.Column<string>(type: "TEXT", nullable: false),
                slug = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_tags", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "post_tags",
            columns: table => new
            {
                post_id = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                tag_id = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_post_tags", x => new { x.post_id, x.tag_id });
                table.ForeignKey(
                    name: "FK_post_tags_posts_post_id",
                    column: x => x.post_id,
                    principalTable: "posts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_post_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_post_tags_tag_id",
            table: "post_tags",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "IX_posts_category",
            table: "posts",
            column: "category");

        migrationBuilder.CreateIndex(
            name: "IX_posts_is_published_published_at",
            table: "posts",
            columns: new[] { "is_published", "published_at" });

        migrationBuilder.CreateIndex(
            name: "IX_posts_slug",
            table: "posts",
            column: "slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_projects_category",
            table: "projects",
            column: "category");

        migrationBuilder.CreateIndex(
            name: "IX_projects_is_published_featured_order",
            table: "projects",
            columns: new[] { "is_published", "featured_order" });

        migrationBuilder.CreateIndex(
            name: "IX_projects_slug",
            table: "projects",
            column: "slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_tags_slug",
            table: "tags",
            column: "slug",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "post_tags");

        migrationBuilder.DropTable(
            name: "projects");

        migrationBuilder.DropTable(
            name: "posts");

        migrationBuilder.DropTable(
            name: "tags");
    }
}
