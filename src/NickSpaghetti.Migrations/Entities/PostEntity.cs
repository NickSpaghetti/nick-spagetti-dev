namespace NickSpaghetti.Migrations;

public sealed class PostEntity
{
    public required string Id { get; init; }
    public required string Slug { get; init; }
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public required string BodyMarkdown { get; init; }
    public required string Category { get; init; }
    public string? CoverImageUrl { get; init; }
    public string? PublishedAt { get; init; }
    public required string CreatedAt { get; init; }
    public required string UpdatedAt { get; init; }
    public bool IsPublished { get; init; }
    public bool IsDeleted { get; init; }
    public string? DeletedAt { get; init; }
}
