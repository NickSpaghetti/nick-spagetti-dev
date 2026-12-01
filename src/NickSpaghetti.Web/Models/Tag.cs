namespace NickSpaghetti.Web.Models;

public sealed record Tag
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Slug { get; init; } = string.Empty;
    public string CreatedAt { get; init; } = string.Empty;
    public string UpdatedAt { get; init; } = string.Empty;
    public long IsDeleted { get; init; }
    public string? DeletedAt { get; init; }
}
