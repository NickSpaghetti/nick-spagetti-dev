using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record PostDetailViewModel(
    string Slug,
    string Title,
    string Summary,
    string Category,
    string FormattedDate,
    int ReadMinutes,
    IReadOnlyList<Tag> Tags,
    string RenderedHtml,
    string? CoverImageUrl = null);
