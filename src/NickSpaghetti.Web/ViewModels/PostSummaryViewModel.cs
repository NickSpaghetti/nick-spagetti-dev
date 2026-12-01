using System.Globalization;
using NickSpaghetti.Web.Models;

namespace NickSpaghetti.Web.ViewModels;

public sealed record PostSummaryViewModel(
    string Slug,
    string Title,
    string Summary,
    string Category,
    string FormattedDate,
    string? CoverImageUrl = null)
{
    public static PostSummaryViewModel FromModel(Post post) =>
        new(
            post.Slug,
            post.Title,
            post.Summary,
            post.Category,
            FormatDate(post.PublishedAt ?? post.UpdatedAt),
            post.CoverImageUrl);

    public static string FormatDate(string? isoTimestamp)
    {
        if (DateTimeOffset.TryParse(isoTimestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset dto))
        {
            return dto.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return string.Empty;
    }
}
