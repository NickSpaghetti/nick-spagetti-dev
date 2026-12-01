using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Extensions;

public static class EnumExtensions
{
    public static string ToQueryValue(this PostStatusFilter status) => status switch
    {
        PostStatusFilter.Draft => "draft",
        PostStatusFilter.Published => "published",
        _ => "all",
    };

    public static int? ToPublishedFlag(this PostStatusFilter status) => status switch
    {
        PostStatusFilter.Draft => 0,
        PostStatusFilter.Published => 1,
        _ => null,
    };

    public static bool TryParsePostStatusFilter(ReadOnlySpan<char> value, out PostStatusFilter status)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (trimmed.IsEmpty || trimmed.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            status = PostStatusFilter.All;
            return true;
        }

        if (trimmed.Equals("draft", StringComparison.OrdinalIgnoreCase))
        {
            status = PostStatusFilter.Draft;
            return true;
        }

        if (trimmed.Equals("published", StringComparison.OrdinalIgnoreCase))
        {
            status = PostStatusFilter.Published;
            return true;
        }

        status = PostStatusFilter.All;
        return false;
    }

    public static string ToSlug(this ProjectCategory category) => category switch
    {
        ProjectCategory.Repo => "repo",
        ProjectCategory.BeastCoast => "beastcoast",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    public static bool TryParseProjectCategory(ReadOnlySpan<char> value, out ProjectCategory category)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (trimmed.Equals("repo", StringComparison.Ordinal))
        {
            category = ProjectCategory.Repo;
            return true;
        }

        if (trimmed.Equals("beastcoast", StringComparison.Ordinal))
        {
            category = ProjectCategory.BeastCoast;
            return true;
        }

        category = default;
        return false;
    }

    public static string ToSlug(this PostCategory category) => category switch
    {
        PostCategory.Devlog => "devlog",
        PostCategory.Blog => "blog",
        PostCategory.Homelab => "homelab",
        PostCategory.Electronics => "electronics",
        PostCategory.GameDevelopment => "game-development",
        PostCategory.Iot => "iot",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    public static string ToLabel(this PostCategory category) => category switch
    {
        PostCategory.Devlog => "devlog",
        PostCategory.Blog => "blog",
        PostCategory.Homelab => "homelab",
        PostCategory.Electronics => "electronics",
        PostCategory.GameDevelopment => "game development",
        PostCategory.Iot => "IoT",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    public static bool TryParsePostCategory(ReadOnlySpan<char> value, out PostCategory category)
    {
        ReadOnlySpan<char> trimmed = value.Trim();
        if (trimmed.Equals("devlog", StringComparison.Ordinal)) { category = PostCategory.Devlog; return true; }
        if (trimmed.Equals("blog", StringComparison.Ordinal)) { category = PostCategory.Blog; return true; }
        if (trimmed.Equals("homelab", StringComparison.Ordinal)) { category = PostCategory.Homelab; return true; }
        if (trimmed.Equals("electronics", StringComparison.Ordinal)) { category = PostCategory.Electronics; return true; }
        if (trimmed.Equals("game-development", StringComparison.Ordinal)) { category = PostCategory.GameDevelopment; return true; }
        if (trimmed.Equals("iot", StringComparison.Ordinal)) { category = PostCategory.Iot; return true; }
        category = default;
        return false;
    }
}
