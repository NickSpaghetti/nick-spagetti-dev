namespace NickSpaghetti.Web.Dtos;

public sealed record CreateProjectRequest(
    string Slug,
    string Name,
    string Tagline,
    string DescriptionMarkdown,
    string Category,
    string? RepoUrl = null,
    string? LiveUrl = null,
    string? TechTagsCsv = null,
    long FeaturedOrder = 10,
    string? CoverImageUrl = null,
    bool IsPublished = false);
