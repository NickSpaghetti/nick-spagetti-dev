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

