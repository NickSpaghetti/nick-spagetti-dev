namespace NickSpaghetti.Migrations;

public sealed class ProjectEntity
{
    public required string Id { get; init; }
    public required string Slug { get; init; }
    public required string Name { get; init; }
    public required string Tagline { get; init; }
    public required string DescriptionMarkdown { get; init; }
    public string? RepoUrl { get; init; }
    public string? LiveUrl { get; init; }
    public required string Category { get; init; }
    public required string TechTagsJson { get; init; }
    public int FeaturedOrder { get; init; }
    public string? CoverImageUrl { get; init; }
    public required string CreatedAt { get; init; }
    public required string UpdatedAt { get; init; }
    public bool IsPublished { get; init; }
    public bool IsDeleted { get; init; }
    public string? DeletedAt { get; init; }
}
