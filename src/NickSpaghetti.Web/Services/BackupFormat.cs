namespace NickSpaghetti.Web.Services;

internal static class BackupFormat
{
    public const string Schema = "nickspaghetti.backup";
    public const int CurrentFormatVersion = 1;

    public const string ManifestEntry = "manifest.json";
    public const string TagsEntry = "tags.json";
    public const string PostsRoot = "posts";
    public const string ProjectsRoot = "projects";

    public static class Frontmatter
    {
        public const string Id = "id";
        public const string Slug = "slug";
        public const string Title = "title";
        public const string Summary = "summary";
        public const string Name = "name";
        public const string Tagline = "tagline";
        public const string Category = "category";
        public const string Status = "status";
        public const string FeaturedOrder = "featured_order";
        public const string RepoUrl = "repo_url";
        public const string LiveUrl = "live_url";
        public const string CoverImageUrl = "cover_image_url";
        public const string TechTagsJson = "tech_tags_json";
        public const string PublishedAt = "published_at";
        public const string CreatedAt = "created_at";
        public const string UpdatedAt = "updated_at";
        public const string Tags = "tags";
    }
}
