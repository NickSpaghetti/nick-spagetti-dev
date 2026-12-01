namespace NickSpaghetti.Web.ViewModels;

public sealed record ProjectDetailViewModel(
    string Slug,
    string Name,
    string Tagline,
    string Category,
    string? RepoUrl,
    string? LiveUrl,
    string? CoverImageUrl,
    IReadOnlyList<string> TechTags,
    string RenderedHtml);
