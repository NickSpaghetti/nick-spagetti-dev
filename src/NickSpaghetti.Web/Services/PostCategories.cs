namespace NickSpaghetti.Web.Services;

public static class PostCategories
{
    public static readonly (string Slug, string Label)[] All =
    [
        ("devlog", "devlog"),
        ("blog", "blog"),
        ("homelab", "homelab"),
        ("electronics", "electronics"),
        ("game-development", "game development"),
        ("iot", "IoT"),
    ];

    public static bool IsValid(ReadOnlySpan<char> category)
    {
        foreach ((string slug, _) in All)
        {
            if (category.Equals(slug, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static string Label(string slug)
    {
        foreach ((string s, string label) in All)
        {
            if (string.Equals(s, slug, StringComparison.Ordinal))
            {
                return label;
            }
        }

        return slug;
    }
}
