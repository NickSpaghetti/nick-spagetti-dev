namespace NickSpaghetti.Migrations;

public sealed class TagEntity
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public required string CreatedAt { get; init; }
    public required string UpdatedAt { get; init; }
    public bool IsDeleted { get; init; }
    public string? DeletedAt { get; init; }
}
