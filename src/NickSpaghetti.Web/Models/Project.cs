namespace NickSpaghetti.Web.Models;

public sealed record Project
{
    public string Id { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Tagline { get; init; } = string.Empty;
    public string DescriptionMarkdown { get; init; } = string.Empty;
    public string? RepoUrl { get; init; }
    public string? LiveUrl { get; init; }
    public string Category { get; init; } = string.Empty;
    public string TechTagsJson { get; init; } = "[]";
    public long FeaturedOrder { get; init; }
    public string? CoverImageUrl { get; init; }
    public string CreatedAt { get; init; } = string.Empty;
    public string UpdatedAt { get; init; } = string.Empty;
    public long IsPublished { get; init; }
    public long IsDeleted { get; init; }
    public string? DeletedAt { get; init; }
}
