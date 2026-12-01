namespace NickSpaghetti.Web.Models;

public sealed record Post
{
    public string Id { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string BodyMarkdown { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string? CoverImageUrl { get; init; }
    public string? PublishedAt { get; init; }
    public string CreatedAt { get; init; } = string.Empty;
    public string UpdatedAt { get; init; } = string.Empty;
    public long IsPublished { get; init; }
    public long IsDeleted { get; init; }
    public string? DeletedAt { get; init; }
}
