CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
    "ProductVersion" TEXT NOT NULL
);

BEGIN TRANSACTION;
CREATE TABLE "posts" (
    "id" TEXT NOT NULL CONSTRAINT "PK_posts" PRIMARY KEY,
    "slug" TEXT NOT NULL,
    "title" TEXT NOT NULL,
    "summary" TEXT NOT NULL,
    "body_markdown" TEXT NOT NULL,
    "category" TEXT NOT NULL,
    "cover_image_url" TEXT NULL,
    "published_at" TEXT NULL,
    "updated_at" TEXT NOT NULL,
    "is_published" INTEGER NOT NULL
);

CREATE TABLE "projects" (
    "id" TEXT NOT NULL CONSTRAINT "PK_projects" PRIMARY KEY,
    "slug" TEXT NOT NULL,
    "name" TEXT NOT NULL,
    "tagline" TEXT NOT NULL,
    "description_markdown" TEXT NOT NULL,
    "repo_url" TEXT NULL,
    "live_url" TEXT NULL,
    "category" TEXT NOT NULL,
    "tech_tags_json" TEXT NOT NULL,
    "featured_order" INTEGER NOT NULL,
    "cover_image_url" TEXT NULL,
    "is_published" INTEGER NOT NULL
);

CREATE TABLE "tags" (
    "id" TEXT NOT NULL CONSTRAINT "PK_tags" PRIMARY KEY,
    "name" TEXT NOT NULL,
    "slug" TEXT NOT NULL
);

CREATE TABLE "post_tags" (
    "post_id" TEXT NOT NULL,
    "tag_id" TEXT NOT NULL,
    CONSTRAINT "PK_post_tags" PRIMARY KEY ("post_id", "tag_id"),
    CONSTRAINT "FK_post_tags_posts_post_id" FOREIGN KEY ("post_id") REFERENCES "posts" ("id") ON DELETE CASCADE,
    CONSTRAINT "FK_post_tags_tags_tag_id" FOREIGN KEY ("tag_id") REFERENCES "tags" ("id") ON DELETE CASCADE
);

CREATE INDEX "IX_post_tags_tag_id" ON "post_tags" ("tag_id");

CREATE INDEX "IX_posts_category" ON "posts" ("category");

CREATE INDEX "IX_posts_is_published_published_at" ON "posts" ("is_published", "published_at");

CREATE UNIQUE INDEX "IX_posts_slug" ON "posts" ("slug");

CREATE INDEX "IX_projects_category" ON "projects" ("category");

CREATE INDEX "IX_projects_is_published_featured_order" ON "projects" ("is_published", "featured_order");

CREATE UNIQUE INDEX "IX_projects_slug" ON "projects" ("slug");

CREATE UNIQUE INDEX "IX_tags_slug" ON "tags" ("slug");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261130193511_InitialSchema', '11.0.0');

COMMIT;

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

