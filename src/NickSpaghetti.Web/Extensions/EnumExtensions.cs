using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Extensions;

public static class EnumExtensions
{
    public static string ToQueryValue(this PostStatusFilter status) =>
        status.ToStringFast(useMetadataAttributes: true);

    public static int? ToPublishedFlag(this PostStatusFilter status) => status switch
    {
        PostStatusFilter.Draft => 0,
        PostStatusFilter.Published => 1,
        _ => null,
    };

    public static bool TryParsePostStatusFilter(ReadOnlySpan<char> value, out PostStatusFilter status)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (trimmed.IsEmpty)
        {
            status = PostStatusFilter.All;
            return true;
        }

        if (!IsNumericLike(trimmed)
            && PostStatusFilterExtensions.TryParse(trimmed, out status, ignoreCase: true, allowMatchingMetadataAttribute: true)
            && PostStatusFilterExtensions.IsDefined(status))
        {
            return true;
        }

        status = PostStatusFilter.All;
        return false;
    }

    public static string ToSlug(this ProjectCategory category) =>
        category.ToStringFast(useMetadataAttributes: true);

    public static bool TryParseProjectCategory(ReadOnlySpan<char> value, out ProjectCategory category)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (!trimmed.IsEmpty
            && !IsNumericLike(trimmed)
            && ProjectCategoryExtensions.TryParse(trimmed, out category, ignoreCase: false, allowMatchingMetadataAttribute: true)
            && ProjectCategoryExtensions.IsDefined(category)
            && trimmed.Equals(category.ToSlug(), StringComparison.Ordinal))
        {
            return true;
        }

        category = default;
        return false;
    }

    public static string ToSlug(this PostCategory category) =>
        category.ToStringFast(useMetadataAttributes: true);

    public static string ToLabel(this PostCategory category) => category switch
    {
        PostCategory.GameDevelopment => "game development",
        PostCategory.Iot => "IoT",
        _ => category.ToStringFast(useMetadataAttributes: true),
    };

    public static bool TryParsePostCategory(ReadOnlySpan<char> value, out PostCategory category)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (!trimmed.IsEmpty
            && !IsNumericLike(trimmed)
            && PostCategoryExtensions.TryParse(trimmed, out category, ignoreCase: false, allowMatchingMetadataAttribute: true)
            && PostCategoryExtensions.IsDefined(category)
            && trimmed.Equals(category.ToSlug(), StringComparison.Ordinal))
        {
            return true;
        }

        category = default;
        return false;
    }

    private static bool IsNumericLike(ReadOnlySpan<char> value) =>
        value.Length > 0 && (char.IsAsciiDigit(value[0]) || value[0] == '-' || value[0] == '+');
}
