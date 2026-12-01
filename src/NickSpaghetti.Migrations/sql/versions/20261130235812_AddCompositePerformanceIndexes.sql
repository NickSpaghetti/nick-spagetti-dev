BEGIN TRANSACTION;
DROP INDEX "IX_projects_is_deleted_is_published_featured_order";

CREATE INDEX "IX_projects_is_deleted_is_published_category_featured_order_name" ON "projects" ("is_deleted", "is_published", "category", "featured_order", "name");

CREATE INDEX "IX_projects_is_deleted_is_published_featured_order_name" ON "projects" ("is_deleted", "is_published", "featured_order", "name");

CREATE INDEX "IX_posts_is_deleted_is_published_category_published_at" ON "posts" ("is_deleted", "is_published", "category", "published_at");

CREATE INDEX "IX_posts_is_deleted_is_published_updated_at" ON "posts" ("is_deleted", "is_published", "updated_at");

CREATE INDEX "IX_posts_is_deleted_updated_at" ON "posts" ("is_deleted", "updated_at");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261130235812_AddCompositePerformanceIndexes', '11.0.0');

COMMIT;

