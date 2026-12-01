using NickSpaghetti.Web.Extensions;
using NickSpaghetti.Web.Models.Enums;

namespace NickSpaghetti.Web.Services;

public static class PostCategories
{
    public static readonly (string Slug, string Label)[] All =
    [
        (PostCategory.Devlog.ToSlug(), PostCategory.Devlog.ToLabel()),
        (PostCategory.Blog.ToSlug(), PostCategory.Blog.ToLabel()),
        (PostCategory.Homelab.ToSlug(), PostCategory.Homelab.ToLabel()),
        (PostCategory.Electronics.ToSlug(), PostCategory.Electronics.ToLabel()),
        (PostCategory.GameDevelopment.ToSlug(), PostCategory.GameDevelopment.ToLabel()),
        (PostCategory.Iot.ToSlug(), PostCategory.Iot.ToLabel()),
    ];

    public static bool IsValid(ReadOnlySpan<char> category) =>
        EnumExtensions.TryParsePostCategory(category, out _);

    public static string Label(string slug) =>
        EnumExtensions.TryParsePostCategory(slug, out PostCategory cat) ? cat.ToLabel() : slug;
}
