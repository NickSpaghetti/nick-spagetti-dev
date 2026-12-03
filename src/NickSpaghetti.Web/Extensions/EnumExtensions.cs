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

    public static string ToLabel(this ProjectCategory category) => category switch
    {
        ProjectCategory.ThreeDPrinting => "3d printing",
        _ => category.ToStringFast(useMetadataAttributes: true),
    };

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

    public static string ToQueryValue(this AdminTab tab) =>
        tab.ToStringFast(useMetadataAttributes: true);

    public static AdminTab ParseAdminTabOrDefault(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (!trimmed.IsEmpty
            && !IsNumericLike(trimmed)
            && AdminTabExtensions.TryParse(trimmed, out AdminTab tab, ignoreCase: true, allowMatchingMetadataAttribute: true)
            && AdminTabExtensions.IsDefined(tab))
        {
            return tab;
        }

        return AdminTab.Posts;
    }

    public static string ToFormValue(this DuplicateResolution resolution) =>
        resolution.ToStringFast(useMetadataAttributes: true);

    public static DuplicateResolution ParseDuplicateResolutionOrDefault(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (!trimmed.IsEmpty
            && !IsNumericLike(trimmed)
            && DuplicateResolutionExtensions.TryParse(trimmed, out DuplicateResolution resolution, ignoreCase: true, allowMatchingMetadataAttribute: true)
            && DuplicateResolutionExtensions.IsDefined(resolution))
        {
            return resolution;
        }

        return DuplicateResolution.Skip;
    }

    public static string ToFormValue(this MarkdownImportKind kind) =>
        kind.ToStringFast(useMetadataAttributes: true);

    public static MarkdownImportKind ParseMarkdownImportKindOrDefault(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (!trimmed.IsEmpty
            && !IsNumericLike(trimmed)
            && MarkdownImportKindExtensions.TryParse(trimmed, out MarkdownImportKind kind, ignoreCase: true, allowMatchingMetadataAttribute: true)
            && MarkdownImportKindExtensions.IsDefined(kind))
        {
            return kind;
        }

        return MarkdownImportKind.Auto;
    }

    public static string ToFolderName(this BackupArchiveFolder folder) =>
        folder.ToStringFast(useMetadataAttributes: true);

    public static bool TryParseBackupArchiveFolder(ReadOnlySpan<char> value, out BackupArchiveFolder folder)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (!trimmed.IsEmpty
            && !IsNumericLike(trimmed)
            && BackupArchiveFolderExtensions.TryParse(trimmed, out folder, ignoreCase: false, allowMatchingMetadataAttribute: true)
            && BackupArchiveFolderExtensions.IsDefined(folder)
            && trimmed.Equals(folder.ToFolderName(), StringComparison.Ordinal))
        {
            return true;
        }

        folder = default;
        return false;
    }

    private static bool IsNumericLike(ReadOnlySpan<char> value) =>
        int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _);
}
