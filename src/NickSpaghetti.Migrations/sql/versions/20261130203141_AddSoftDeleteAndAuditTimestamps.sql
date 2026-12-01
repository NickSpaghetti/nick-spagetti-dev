BEGIN TRANSACTION;
DROP INDEX "IX_projects_category";

DROP INDEX "IX_projects_is_published_featured_order";

DROP INDEX "IX_posts_category";

DROP INDEX "IX_posts_is_published_published_at";

ALTER TABLE "tags" ADD "created_at" TEXT NOT NULL DEFAULT '';

ALTER TABLE "tags" ADD "deleted_at" TEXT NULL;

ALTER TABLE "tags" ADD "is_deleted" INTEGER NOT NULL DEFAULT 0;

ALTER TABLE "tags" ADD "updated_at" TEXT NOT NULL DEFAULT '';

ALTER TABLE "projects" ADD "created_at" TEXT NOT NULL DEFAULT '';

ALTER TABLE "projects" ADD "deleted_at" TEXT NULL;

ALTER TABLE "projects" ADD "is_deleted" INTEGER NOT NULL DEFAULT 0;

ALTER TABLE "projects" ADD "updated_at" TEXT NOT NULL DEFAULT '';

ALTER TABLE "posts" ADD "created_at" TEXT NOT NULL DEFAULT '';

ALTER TABLE "posts" ADD "deleted_at" TEXT NULL;

ALTER TABLE "posts" ADD "is_deleted" INTEGER NOT NULL DEFAULT 0;

CREATE INDEX "IX_tags_is_deleted" ON "tags" ("is_deleted");

CREATE INDEX "IX_projects_is_deleted_category" ON "projects" ("is_deleted", "category");

CREATE INDEX "IX_projects_is_deleted_is_published_featured_order" ON "projects" ("is_deleted", "is_published", "featured_order");

CREATE INDEX "IX_posts_is_deleted_category" ON "posts" ("is_deleted", "category");

CREATE INDEX "IX_posts_is_deleted_is_published_published_at" ON "posts" ("is_deleted", "is_published", "published_at");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261130203141_AddSoftDeleteAndAuditTimestamps', '11.0.0');

COMMIT;

