namespace NickSpaghetti.Web.Dtos;

public sealed record CreatePostRequest(
    string Slug,
    string Title,
    string Summary,
    string BodyMarkdown,
    string Category,
    string? CoverImageUrl,
    bool IsPublished);
