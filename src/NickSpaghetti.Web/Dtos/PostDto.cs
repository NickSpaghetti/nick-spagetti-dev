using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.Dtos;

public sealed record PostDto(
    string Id,
    string Slug,
    string Title,
    string Summary,
    string BodyMarkdown,
    string Category,
    string? CoverImageUrl,
    string? PublishedAt,
    string CreatedAt,
    string UpdatedAt,
    bool IsPublished)
{
    public static PostDto FromModel(Post post) =>
        new(
            post.Id,
            post.Slug,
            post.Title,
            post.Summary,
            post.BodyMarkdown ?? string.Empty,
            post.Category,
            post.CoverImageUrl,
            post.PublishedAt,
            post.CreatedAt,
            post.UpdatedAt,
            post.IsPublished == 1);
}
